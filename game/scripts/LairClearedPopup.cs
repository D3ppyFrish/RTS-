using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Units;

namespace Rts.Game;

/// <summary>
/// The pop-up a cleared lair's alert opens (issue #309): what your units found there (the lair's lore in the data),
/// the goods it paid into your storage, and what your faction can make of the den it left. Look there moves the
/// camera to the den, Close (or clicking the alert again) hides it. Named lair_popup, with lair_popup_title,
/// lair_popup_look and lair_popup_close, for scripted input.
/// </summary>
public partial class LairClearedPopup : PanelContainer
{
    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private Label _title = null!, _lore = null!, _spoils = null!, _den = null!;
    private GameEvent _event;

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        Name = "lair_popup";
        Visible = false;
        CustomMinimumSize = new Vector2(520, 0);
        AddThemeStyleboxOverride("panel", UiStyle.Box(UiStyle.Current.Fill, new Color(0.18f, 0.45f, 0.24f), alpha: 0.97f, margin: 20));
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        AddChild(column);

        _title = Hud.MakeLabel("", 24);
        _title.Name = "lair_popup_title";
        _title.ThemeTypeVariation = UiStyle.Heading;
        _title.HorizontalAlignment = HorizontalAlignment.Center;
        column.AddChild(_title);
        _lore = Wrapped(16);
        _lore.AddThemeColorOverride("font_color", new Color(0.93f, 0.89f, 0.78f));
        column.AddChild(_lore);
        _spoils = Wrapped(15);
        column.AddChild(_spoils);
        _den = Wrapped(15);
        column.AddChild(_den);

        var row = new HBoxContainer { Alignment = BoxContainer.AlignmentMode.Center };
        row.AddThemeConstantOverride("separation", 12);
        column.AddChild(row);
        var look = Hud.MakeButton("Look there");
        look.Name = "lair_popup_look";
        look.ToggleMode = false;
        Hud.Frame(look, Hud.AccentColour);
        look.Pressed += () => _control.LookAt(_event.X, _event.Y, _event.Z);
        row.AddChild(look);
        var close = Hud.MakeButton("Close");
        close.Name = "lair_popup_close";
        close.ToggleMode = false;
        Hud.Frame(close, Hud.PlainColour);
        close.Pressed += () => Visible = false;
        row.AddChild(close);
    }

    private static Label Wrapped(int size)
    {
        var label = Hud.MakeLabel("", size);
        label.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        label.CustomMinimumSize = new Vector2(480, 0);
        return label;
    }

    /// <summary>Closes the pop-up if it shows <paramref name="e"/> (its alert was dismissed).</summary>
    public void CloseIf(GameEvent e)
    {
        if (Visible && _event.Seq == e.Seq) Visible = false;
    }

    /// <summary>A right-click on the pop-up closes it, as on its alert (issue #310).</summary>
    public override void _GuiInput(InputEvent ev)
    {
        if (ev is not InputEventMouseButton { ButtonIndex: MouseButton.Right, Pressed: true }) return;
        Visible = false;
        AcceptEvent();
    }

    /// <summary>Opens the pop-up for a <see cref="GameEventKind.LairCleared"/> event, or closes it if it shows that one already.</summary>
    public void Toggle(GameEvent e)
    {
        if (Visible && _event.Seq == e.Seq)
        {
            Visible = false;
            return;
        }
        if (_sim.Monsters.GetLair(e.Subject) is not { } lair) return;
        _event = e;
        var monster = lair.Monster;
        _title.Text = $"{monster.Name} lair cleared";
        _lore.Text = lair.Monster.Lair!.Lore;
        _lore.Visible = _lore.Text.Length > 0;
        _spoils.Text = Spoils(e.Player, lair);
        _spoils.Visible = _spoils.Text.Length > 0;
        _den.Text = Den(e.Player, lair);
        _den.Visible = _den.Text.Length > 0;
        Visible = true;
    }

    /// <summary>What the lair paid, or why it paid nothing.</summary>
    private string Spoils(int player, Lair lair)
    {
        if (lair.Spoils.Length > 0) return $"Spoils: {Hud.CostText(lair.Spoils)}, carried to your nearest storage.";
        if (_sim.Economy.Faction(player).TamesMonsters)
            return $"Your people take beasts, not spoils: every {Lower(lair.Monster.Name)} you beat waits for you to keep it or ride it.";
        if (lair.Monster.Lair!.Reward.Length > 0)
            return $"Its spoils ({Hud.CostText(lair.Monster.Lair.Reward)}) were left behind: you had no storage to carry them to.";
        return "";
    }

    /// <summary>What the player's faction can make of the den the lair left.</summary>
    private string Den(int player, Lair lair)
    {
        if (lair.Monster.Lair!.DuskTree) return "";
        string den = $"the {Lower(lair.Monster.Name)} den";
        if (lair.Used && lair.UsedBy == Simulation.WildPlayer && _sim.Monsters.Tenant(lair) is { } tenant)
            return $"A pack of {Hud.Plural(Lower(tenant.Monster.Name))} has moved into {den}: it is theirs now.";
        if (lair.Used) return lair.UsedBy == player ? $"You have used {den}." : $"Someone else has used {den}: it is gone.";
        var use = _sim.Monsters.DenUse(player, lair);
        if (use?.Building is { } b)
            return $"At {den}: select workers near it to make it a {Lower(b.Name)} ({Hud.CostText(b.Cost)}).";
        if (use?.Form is { } form)
            return $"At {den}: a {Lower(form.EvolvesFrom!.Name)} brought there can become a {Lower(form.Name)}, a form it can get nowhere else.";
        if (use?.Relic is { } relic)
            return $"At {den}: a fighting unit of yours brought there can take up the {Lower(relic.Name)}{Hud.RelicText(relic)}.";
        return "";
    }

    private static string Lower(string name) => name.Length == 0 ? name : char.ToLowerInvariant(name[0]) + name[1..];

    /// <summary>For scripted tests.</summary>
    public string Describe() => $"lair_popup={(Visible ? 1 : 0)}";
}
