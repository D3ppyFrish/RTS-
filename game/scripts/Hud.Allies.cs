using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;


namespace Rts.Game;

/// <summary>
/// The Allies button under the top bar and its menu (see <see cref="AllianceSystem"/>, <see cref="PlayerControl"/>'s
/// ally calls): call every ally to attack or hold a spot you click, or to your town; per ally, ask for goods, send goods,
/// and answer their waiting call. The button itself says when an ally is calling on you.
/// </summary>
public partial class Hud
{
    private static readonly Good[] AllyGoodsShown = { Good.Food, Good.Wood, Good.Stone, Good.Gold };
    private Button? _alliesButton;
    private PanelContainer? _allyMenu;
    private Button _allyAttack = null!, _allyHold = null!, _allyHelp = null!;
    private readonly List<(int Ally, Control Row, Label Name, Control Answer, Label Call)> _allyRows = new();

    /// <summary>The Allies button, first in the row under the top bar, and its menu (only in a match with allies of yours).</summary>
    private void BuildAllies(HFlowContainer under)
    {
        int me = PlayerControl.LocalPlayer;
        var allies = new List<int>();
        foreach (int p in _sim.Match.Players)
            if (_sim.Allies.Allied(me, p)) allies.Add(p);
        if (allies.Count == 0) return;

        _alliesButton = MakeButton("Allies");
        _alliesButton.Name = "allies_button";
        _alliesButton.ToggleMode = true;
        _alliesButton.AddThemeFontSizeOverride("font_size", 14);
        _alliesButton.Toggled += on => { if (_allyMenu != null) _allyMenu.Visible = on; };
        under.AddChild(_alliesButton);

        _allyMenu = new PanelContainer { Name = "ally_menu", Visible = false };
        _allyMenu.AddThemeStyleboxOverride("panel", UiStyle.Panel());
        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 4);
        _allyMenu.AddChild(column);
        var title = MakeLabel("Call your allies", 15);
        title.ThemeTypeVariation = UiStyle.Heading;
        column.AddChild(title);
        var calls = new HBoxContainer();
        calls.AddThemeConstantOverride("separation", 4);
        column.AddChild(calls);
        _allyAttack = AllyButton(calls, "ally_attack", "Attack here", "Click an enemy town: your allies gather short of it and strike once your army comes (or after two minutes)");
        _allyAttack.ToggleMode = true;
        _allyAttack.Pressed += () => _control.ToggleAllyCall(AllyCallKind.Attack);
        _allyHold = AllyButton(calls, "ally_defend", "Hold here", "Click a place: your allies send soldiers to hold it with you for three minutes");
        _allyHold.ToggleMode = true;
        _allyHold.Pressed += () => _control.ToggleAllyCall(AllyCallKind.Defend);
        _allyHelp = AllyButton(calls, "ally_help", "Help my town", "Call your allies to your town hall nearest where you look, until the enemy there is seen off");
        _allyHelp.Pressed += () => _control.CallForHelp();

        foreach (int ally in allies)
        {
            var row = new VBoxContainer { Name = $"ally_{ally}" };
            row.AddThemeConstantOverride("separation", 2);
            column.AddChild(row);
            var name = MakeLabel("", 14);
            name.AddThemeColorOverride("font_color", UnitRenderer.TeamColors[ally].Lightened(0.45f));
            row.AddChild(name);
            var goods = new HBoxContainer();
            goods.AddThemeConstantOverride("separation", 3);
            row.AddChild(goods);
            goods.AddChild(DimLabel("Ask"));
            foreach (var g in AllyGoodsShown)
            {
                var good = g;
                AllyButton(goods, $"ally_{ally}_ask_{Lower(good)}", "", $"Ask them for {PlayerControl.AllyGoods} {Lower(good)}: they send it if they have it to spare",
                    UiIcons.For(good)).Pressed += () => _control.AskAlly(ally, good);
            }
            goods.AddChild(DimLabel("  Send"));
            foreach (var g in AllyGoodsShown)
            {
                var good = g;
                AllyButton(goods, $"ally_{ally}_send_{Lower(good)}", "", $"Send them {PlayerControl.AllyGoods} {Lower(good)} from your storage nearest your town hall",
                    UiIcons.For(good)).Pressed += () => _control.SendAlly(ally, good);
            }
            var answer = new HBoxContainer { Visible = false };
            answer.AddThemeConstantOverride("separation", 4);
            row.AddChild(answer);
            var call = MakeLabel("", 13);
            call.AddThemeColorOverride("font_color", new Color(1f, 0.85f, 0.45f));
            answer.AddChild(call);
            AllyButton(answer, $"ally_{ally}_yes", "Yes", "Tell them you come (or send the goods)").Pressed += () => _control.AnswerAlly(ally, true);
            AllyButton(answer, $"ally_{ally}_no", "No", "Tell them you cannot").Pressed += () => _control.AnswerAlly(ally, false);
            _allyRows.Add((ally, row, name, answer, call));
        }
    }

    private static string Lower(Good g) => g.ToString().ToLowerInvariant();

    private static Label DimLabel(string text)
    {
        var l = MakeLabel(text, 13);
        l.ThemeTypeVariation = UiStyle.Dim;
        l.SizeFlagsVertical = Control.SizeFlags.ShrinkCenter;
        return l;
    }

    private static Button AllyButton(Control parent, string name, string text, string tip, Texture2D? icon = null)
    {
        var b = MakeButton(text);
        b.Name = name;
        b.ToggleMode = false;
        b.TooltipText = tip;
        b.AddThemeFontSizeOverride("font_size", 13);
        b.CustomMinimumSize = new Vector2(icon != null ? 30 : 52, 0);
        if (icon != null) b.Icon = icon;
        parent.AddChild(b);
        return b;
    }

    /// <summary>The Allies button's text (an ally calling on you stands out), the menu under it, and each ally's line.</summary>
    private void RefreshAllies()
    {
        if (_alliesButton == null || _allyMenu == null) return;
        int calling = 0, left = 0;
        foreach (var (ally, row, name, answer, call) in _allyRows)
        {
            bool inPlay = _sim.Match.InPlay(ally);
            row.Visible = inPlay;
            if (!inPlay) continue;
            left++;
            var faction = _sim.Economy.Player(ally).Faction.Name;
            name.Text = _sim.Leaders.Of(ally) is { } leader ? $"The {faction}, led by {leader.Name}" : $"The {faction}";
            var waiting = _control.WaitingCall(ally);
            answer.Visible = waiting != null;
            if (waiting == null) continue;
            calling++;
            call.Text = waiting.Kind switch
            {
                AllyCallKind.Attack => $"call you to attack at {waiting.X},{waiting.Z}",
                AllyCallKind.Defend => $"ask you to hold {waiting.X},{waiting.Z}",
                AllyCallKind.Help => "call for help at their town",
                _ => $"ask for {waiting.Amount} {Lower(waiting.Good)}",
            };
        }
        _alliesButton.Visible = left > 0;
        if (left == 0) _allyMenu.Visible = false;
        _alliesButton.Text = calling > 0 ? $"Allies: {calling} calling!" : $"Allies ({left})";
        _alliesButton.TooltipText = "Your allies: you share sight, fight on one side and win together. Click for the menu: " +
                                    "call them to attack or hold a place, or to your town; ask them for goods, send them yours, and answer their calls.";
        Frame(_alliesButton, calling > 0 ? new Color(0.62f, 0.5f, 0.16f) : new Color(0.18f, 0.45f, 0.24f));
        bool tool = _control.Tool == PlayerControl.ToolMode.AllyCall;
        _allyAttack.SetPressedNoSignal(tool && _control.AllyTool == AllyCallKind.Attack);
        _allyHold.SetPressedNoSignal(tool && _control.AllyTool == AllyCallKind.Defend);
        if (_allyMenu.Visible)
        {
            var r = _alliesButton.GetGlobalRect();
            // Under its button, kept inside the window, and over the corner buttons it may reach.
            float right = GetViewport().GetVisibleRect().Size.X - 8;
            _allyMenu.Position = new Vector2(Mathf.Max(8, Mathf.Min(r.Position.X, right - _allyMenu.Size.X)), r.End.Y + 4);
            if (_allyMenu.GetIndex() != _allyMenu.GetParent().GetChildCount() - 1) _allyMenu.MoveToFront();
        }
    }

    /// <summary>For scripted tests: allies, whether the menu is open and the calls waiting on you.</summary>
    public string AlliesState()
    {
        int me = PlayerControl.LocalPlayer;
        int waiting = _sim.Allies.Waiting(me).Count;
        return $"allies={_sim.Allies.AlliesOf(me).Count} ally_menu={(_allyMenu?.Visible == true ? 1 : 0)} ally_waiting={waiting} " +
               $"ally_calls={_sim.Allies.CallsMade} ally_agreed={_sim.Allies.Agreed} ally_refused={_sim.Allies.Refused} ally_gifts={_sim.Allies.Gifts} " +
               $"ally_goods={_sim.Allies.GoodsGiven} ally_tool={(_control.Tool == PlayerControl.ToolMode.AllyCall ? _control.AllyTool.ToString().ToLowerInvariant() : "none")}";
    }
}
