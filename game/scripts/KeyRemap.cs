using Godot;

namespace Rts.Game;

/// <summary>
/// Turns each key the player presses into the key its action started on (<see cref="KeyBindings.Translate"/>),
/// before the HUD and the player's controls see it. They read keys in their unhandled input, after every node's
/// input, so this one node serves them all. Keys typed into a text box (the chat line, a save's name) are left alone.
/// </summary>
public partial class KeyRemap : Node
{
    public override void _Input(InputEvent e)
    {
        if (e is not InputEventKey key) return;
        if (GetViewport().GuiGetFocusOwner() is LineEdit or TextEdit) return;
        if (!KeyBindings.Translate(key)) GetViewport().SetInputAsHandled();
    }
}
