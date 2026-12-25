using System.Collections.Generic;
using Godot;
using Rts.Sim;
using Rts.Sim.Economy;

namespace Rts.Game;

/// <summary>
/// The Blueprints panel (Shift+B, or the Blueprints button in the build panel): the ready-made town blueprints for your
/// faction and the ones you saved, kept between matches (<see cref="BlueprintBook"/>). Each has Place, which picks it up
/// to lay down; Governor, which lets your town governors build it; and, for yours, Delete. At the top a name and Save
/// part of a town: draw a box round your buildings to keep them as a new blueprint. Buttons are named for scripted
/// input: <c>blueprint_save</c>, <c>blueprint_place_N</c>, <c>blueprint_governor_N</c>, <c>blueprint_delete_N</c> (N
/// counted from 0 down the list) and <c>blueprint_close</c>.
/// </summary>
public partial class BlueprintPanel : PanelContainer
{
    private Simulation _sim = null!;
    private PlayerControl _control = null!;
    private VBoxContainer _rows = null!;
    private LineEdit _name = null!;
    private string _shownKey = "";

    public void Init(Simulation sim, PlayerControl control)
    {
        _sim = sim;
        _control = control;
        Name = "blueprint_panel";
        AddThemeStyleboxOverride("panel", UiStyle.Panel(0.97f, 18));

        var column = new VBoxContainer();
        column.AddThemeConstantOverride("separation", 10);
        AddChild(column);

        var header = new HBoxContainer();
        header.AddThemeConstantOverride("separation", 14);
        column.AddChild(header);
        var title = MakeLabel("Town blueprints", 24);
        title.ThemeTypeVariation = UiStyle.Heading;
        header.AddChild(title);
        header.AddChild(new Control { SizeFlagsHorizontal = SizeFlags.ExpandFill, MouseFilter = MouseFilterEnum.Ignore });
        var close = new Button { Text = "Close  [Shift+B]", FocusMode = FocusModeEnum.None, Name = "blueprint_close" };
        close.Pressed += _control.ToggleBlueprints;
        header.AddChild(close);

        var hint = MakeLabel("Place one and click where it goes: T turns it, Shift+click lays another. Its buildings are planned " +
                             "and started in a sensible order as the goods come in, by the workers you had selected and your " +
                             "automatic workers. What does not fit there shows red and is left out.", 13);
        hint.ThemeTypeVariation = UiStyle.Dim;
        hint.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        hint.CustomMinimumSize = new Vector2(640, 0);
        column.AddChild(hint);

        var save = new HBoxContainer();
        save.AddThemeConstantOverride("separation", 8);
        column.AddChild(save);
        _name = new LineEdit
        {
            Name = "blueprint_name", PlaceholderText = "Name for a new blueprint", MaxLength = Blueprint.MaxName,
            CustomMinimumSize = new Vector2(260, 0),
        };
        save.AddChild(_name);
        var saveButton = new Button { Text = "Save part of a town", FocusMode = FocusModeEnum.None, Name = "blueprint_save" };
        saveButton.TooltipText = "Draw a box round buildings of yours to keep them as a blueprint, for this match and the next";
        saveButton.Pressed += () =>
        {
            _control.StartSaveBlueprint(_name.Text);
            _name.Text = "";
            _name.ReleaseFocus();
        };
        save.AddChild(saveButton);

        var scroll = new ScrollContainer
        {
            CustomMinimumSize = new Vector2(640, 380),
            HorizontalScrollMode = ScrollContainer.ScrollMode.Disabled,
        };
        column.AddChild(scroll);
        _rows = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        _rows.AddThemeConstantOverride("separation", 6);
        scroll.AddChild(_rows);
    }

    /// <summary>Called as the panel opens, and each frame while it is open: the list again if it changed.</summary>
    public void Refresh()
    {
        var choices = _control.BlueprintChoices();
        var key = new System.Text.StringBuilder();
        foreach (var c in choices) key.Append(c.Key).Append(BlueprintBook.ForGovernor(c.Key) ? '+' : '-');
        if (key.ToString() == _shownKey) return;
        _shownKey = key.ToString();
        foreach (var child in _rows.GetChildren()) child.QueueFree();
        _rows.AddChild(Section("Yours"));
        if (choices.Count == 0 || choices[0].ReadyMade)
        {
            var none = MakeLabel("None yet: name one above and draw a box round part of your town.", 13);
            none.ThemeTypeVariation = UiStyle.Dim;
            _rows.AddChild(none);
        }
        bool readyShown = false;
        for (int n = 0; n < choices.Count; n++)
        {
            var c = choices[n];
            if (c.ReadyMade && !readyShown) { _rows.AddChild(Section("Ready-made")); readyShown = true; }
            _rows.AddChild(Row(c, n));
        }
    }

    private Control Row(PlayerControl.BlueprintChoice c, int n)
    {
        var row = new HBoxContainer();
        row.AddThemeConstantOverride("separation", 8);
        var words = new VBoxContainer { SizeFlagsHorizontal = SizeFlags.ExpandFill };
        words.AddThemeConstantOverride("separation", 0);
        row.AddChild(words);
        var (w, d) = c.Blueprint.Size(_sim.Content);
        words.AddChild(MakeLabel($"{c.Blueprint.Name}   ({w} by {d})", 16));
        var text = MakeLabel(c.Text, 12);
        text.ThemeTypeVariation = UiStyle.Dim;
        text.AutowrapMode = TextServer.AutowrapMode.WordSmart;
        text.CustomMinimumSize = new Vector2(360, 0);
        words.AddChild(text);

        var place = new Button { Text = "Place", FocusMode = FocusModeEnum.None, Name = $"blueprint_place_{n}" };
        place.Pressed += () => _control.StartBlueprint(c.Blueprint);
        row.AddChild(place);
        var governor = new CheckButton
        {
            Text = "Governor", FocusMode = FocusModeEnum.None, Name = $"blueprint_governor_{n}",
            ButtonPressed = BlueprintBook.ForGovernor(c.Key),
            TooltipText = "Your town governors build it too, up to twice in each town, where it fits round the town hall",
        };
        string key = c.Key;
        governor.Toggled += on => _control.SetGovernorBlueprint(key, on);
        row.AddChild(governor);
        if (!c.ReadyMade)
        {
            var delete = new Button { Text = "Delete", FocusMode = FocusModeEnum.None, Name = $"blueprint_delete_{n}" };
            string name = c.Blueprint.Name;
            delete.Pressed += () => _control.DeleteBlueprint(name);
            row.AddChild(delete);
        }
        return row;
    }

    private static Label Section(string text)
    {
        var label = MakeLabel(text, 15);
        label.ThemeTypeVariation = UiStyle.Dim;
        return label;
    }

    private static Label MakeLabel(string text, int size)
    {
        var label = new Label { Text = text, MouseFilter = MouseFilterEnum.Ignore };
        label.AddThemeFontSizeOverride("font_size", size);
        return label;
    }
}
