using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.RegularExpressions;
using Godot;

namespace Rts.Game;

/// <summary>A key and the modifiers held with it.</summary>
public readonly record struct KeyChord(Key Key, bool Ctrl = false, bool Shift = false, bool Alt = false)
{
    public static readonly KeyChord None = new(Key.None);

    /// <summary>The chord without its modifiers.</summary>
    public KeyChord Plain => new(Key);

    /// <summary>How the chord is written on a button: "Ctrl+Shift+U", ";", "PageDown".</summary>
    public string Text
    {
        get
        {
            if (Key == Key.None) return "none";
            string mods = (Ctrl ? "Ctrl+" : "") + (Shift ? "Shift+" : "") + (Alt ? "Alt+" : "");
            return mods + KeyBindings.KeyText(Key);
        }
    }

    /// <summary>How the chord is kept in the settings file: "ctrl+shift+U".</summary>
    public string ToConfig() =>
        (Ctrl ? "ctrl+" : "") + (Shift ? "shift+" : "") + (Alt ? "alt+" : "") + OS.GetKeycodeString(Key);

    public static KeyChord FromConfig(string text)
    {
        bool ctrl = false, shift = false, alt = false;
        string rest = text;
        while (true)
        {
            if (rest.StartsWith("ctrl+", StringComparison.Ordinal)) { ctrl = true; rest = rest[5..]; }
            else if (rest.StartsWith("shift+", StringComparison.Ordinal)) { shift = true; rest = rest[6..]; }
            else if (rest.StartsWith("alt+", StringComparison.Ordinal)) { alt = true; rest = rest[4..]; }
            else break;
        }
        var key = rest.Length == 0 ? Key.None : OS.FindKeycodeFromString(rest);
        return key == Key.None ? None : new KeyChord(key, ctrl, shift, alt);
    }
}

/// <summary>How an action's key is used.</summary>
public enum HotkeyKind
{
    /// <summary>Fires once when its chord is pressed.</summary>
    Press,
    /// <summary>Works while its key is held, whatever modifiers are held with it (the camera keys); no modifiers.</summary>
    Held,
    /// <summary>A control group: the key alone picks the group, Ctrl with it sets it; no modifiers.</summary>
    Group,
}

/// <summary>A rebindable action: what it is called, which list it shows in, and the key it starts on.</summary>
public sealed record HotkeyAction(string Id, string Group, string Name, KeyChord Default, HotkeyKind Kind = HotkeyKind.Press);

/// <summary>
/// The player's hotkeys: every rebindable action and the key it is on, kept between sessions in user://hotkeys.cfg
/// and changed from the Options panel's Hotkeys page (<see cref="OptionsPanel"/>). The game's own key handling keeps
/// asking for the keys it always has; <see cref="Translate"/> turns each key the player presses into the key its
/// action started on before anything else sees it, so a rebound key does what its action did and the key it left
/// does nothing (unless another action was put on it). The camera keys are polled while held, through
/// <see cref="Held"/>. Like <see cref="GameSettings"/>, a scripted or screenshot run starts from the defaults and
/// saves nothing. Nothing here touches the simulation.
/// </summary>
public static class KeyBindings
{
    private const string File = "user://hotkeys.cfg";

    private static KeyChord K(Key key) => new(key);
    private static KeyChord Ctrl(Key key) => new(key, Ctrl: true);
    private static KeyChord Shift(Key key) => new(key, Shift: true);
    private static KeyChord CtrlShift(Key key) => new(key, Ctrl: true, Shift: true);

    public const string Camera = "Camera";
    public const string GameGroup = "Game";
    public const string Panels = "Panels and menus";
    public const string Orders = "Selection and orders";
    public const string Groups = "Control groups";
    public const string Build = "Building";
    public const string Tools = "Tools";
    public const string Powers = "Faction powers";

    /// <summary>Every rebindable action, in the order the Hotkeys page lists them.</summary>
    public static readonly HotkeyAction[] Actions = BuildActions();

    private static HotkeyAction[] BuildActions()
    {
        var list = new List<HotkeyAction>
        {
            new("camera_up", Camera, "Pan up", K(Key.W), HotkeyKind.Held),
            new("camera_down", Camera, "Pan down", K(Key.S), HotkeyKind.Held),
            new("camera_left", Camera, "Pan left", K(Key.A), HotkeyKind.Held),
            new("camera_right", Camera, "Pan right", K(Key.D), HotkeyKind.Held),
            new("camera_turn_left", Camera, "Turn left", K(Key.Q), HotkeyKind.Held),
            new("camera_turn_right", Camera, "Turn right", K(Key.E), HotkeyKind.Held),
            new("camera_tilt_up", Camera, "Tilt up", K(Key.R), HotkeyKind.Held),
            new("camera_tilt_down", Camera, "Tilt down", K(Key.F), HotkeyKind.Held),
            new("action_camera", Camera, "Action camera (follow the action)", Shift(Key.C)),

            new("pause", GameGroup, "Pause", K(Key.Space)),
            new("slower", GameGroup, "Slower", K(Key.Minus)),
            new("faster", GameGroup, "Faster", K(Key.Equal)),
            new("slice_lower", GameGroup, "Height slice down", K(Key.Pagedown)),
            new("slice_raise", GameGroup, "Height slice up", K(Key.Pageup)),
            new("slice_off", GameGroup, "Height slice off", K(Key.Home)),
            new("slice_selection", GameGroup, "Height slice to the selection's level", K(Key.End)),
            new("save", GameGroup, "Save the match", K(Key.F10)),
            new("sound", GameGroup, "Sound on, quiet, off", K(Key.F12)),
            new("show_badges", GameGroup, "Show unit badges (hold)", K(Key.Quoteleft), HotkeyKind.Held),

            new("options", Panels, "Options", K(Key.F11)),
            new("encyclopedia", Panels, "Encyclopedia", K(Key.F1)),
            new("controls_tab", Panels, "Key hints", K(Key.F4)),
            new("build_tab", Panels, "Build panel", K(Key.F5)),
            new("minimap", Panels, "Minimap", K(Key.F3)),
            new("tech_tree", Panels, "Tech tree", K(Key.K)),
            new("empire", Panels, "Empire", K(Key.F6)),
            new("priorities", Panels, "Work priorities", Ctrl(Key.J)),
            new("plan_mode", Panels, "Plan mode", K(Key.Tab)),
            new("blueprints", Panels, "Town blueprints", Shift(Key.B)),
            new("blueprint_turn", Panels, "Turn a blueprint", Shift(Key.T)),

            new("idle_worker", Orders, "Next idle worker", K(Key.Period)),
            new("idle_building", Orders, "Next idle building", Shift(Key.Period)),
            new("select_army", Orders, "Select army", K(Key.F2)),
            new("select_guard", Orders, "Select town guard", Shift(Key.F2)),
            new("select_scouts", Orders, "Select scouts", Ctrl(Key.F2)),
            new("form_army", Orders, "Form an army", K(Key.F8)),
            new("explore", Orders, "Explore", K(Key.F9)),
            new("patrol_area", Orders, "Patrol an area", Shift(Key.F9)),
            new("stance", Orders, "Next stance", K(Key.V)),
            new("defend_town", Orders, "Defend the town", Shift(Key.V)),
            new("auto", Orders, "Automatic workers (casters: auto-cast)", K(Key.J)),
            new("auto_all", Orders, "All workers automatic", Shift(Key.J)),
            new("train", Orders, "Train, upgrade", K(Key.U)),
            new("upgrade", Orders, "Upgrade where U trains", Ctrl(Key.U)),
            new("upgrade_one", Orders, "Upgrade one wall, governor mode", Shift(Key.U)),
            new("governor_focus", Orders, "Governor's focus", CtrlShift(Key.U)),
            new("repeat", Orders, "Repeat training", K(Key.P)),
            new("rebuild", Orders, "Rebuild orders", Shift(Key.P)),
            new("cancel_plan", Orders, "Remove plan", K(Key.Delete)),
        };
        for (int g = 1; g <= 10; g++)
        {
            int digit = g % 10;
            list.Add(new($"group_{digit}", Groups, $"Group {digit}", K(Key.Key0 + digit), HotkeyKind.Group));
        }
        list.AddRange(new HotkeyAction[]
        {
            new("build_house", Build, "House", K(Key.H)),
            new("build_storehouse", Build, "Storehouse", K(Key.G)),
            new("build_farm", Build, "Farm", K(Key.C)),
            new("build_barracks", Build, "Barracks", K(Key.B)),
            new("build_smelter", Build, "Smelter", K(Key.M)),
            new("build_town_hall", Build, "Town hall", K(Key.N)),
            new("build_barrier_gate", Build, "Gate", K(Key.O)),
            new("build_watchtower", Build, "Watchtower", K(Key.Slash)),
            new("build_stone_tower", Build, "Stone tower", K(Key.Backslash)),
            new("build_torch", Build, "Torch", K(Key.I)),
            new("build_campfire", Build, "Campfire", K(Key.Semicolon)),
            new("road", Build, "Road", K(Key.L)),

            new("wall", Tools, "Wall", K(Key.Y)),
            new("bridge", Tools, "Bridge", K(Key.Apostrophe)),
            new("dig", Tools, "Dig", K(Key.Z)),
            new("dig_shallower", Tools, "Dig shallower", K(Key.Bracketleft)),
            new("dig_deeper", Tools, "Dig deeper", K(Key.Bracketright)),
            new("tunnel", Tools, "Tunnel", K(Key.X)),
            new("ramp", Tools, "Ramp", Shift(Key.X)),
            new("ladder", Tools, "Ladder", Shift(Key.K)),
            new("dam", Tools, "Dam", Shift(Key.O)),
            new("chasm", Tools, "Chasm", Shift(Key.Z)),
            new("fell", Tools, "Fell tree", Ctrl(Key.X)),
            new("prospect", Tools, "Sound for ore", Ctrl(Key.Z)),
            new("kindle", Tools, "Set fire", Ctrl(Key.I)),

            new("shield_wall", Powers, "Shield wall", Ctrl(Key.V)),
            new("forced_march", Powers, "Forced march", Ctrl(Key.W)),
            new("beat_charge", Powers, "Beat the charge", Ctrl(Key.C)),
            new("ring_bell", Powers, "Ring the bell", Ctrl(Key.E)),
            new("molt", Powers, "Molt", Ctrl(Key.M)),
            new("smoke", Powers, "Smoke bomb", Ctrl(Key.B)),
            new("caltrops", Powers, "Caltrops", Ctrl(Key.F)),
            new("firebrands", Powers, "Firebrands", CtrlShift(Key.F)),
            new("dig_in", Powers, "Dig in", CtrlShift(Key.D)),
            new("stampede", Powers, "Stampede", Ctrl(Key.S)),
            new("gaze", Powers, "Gaze", Ctrl(Key.G)),
            new("shadow_step", Powers, "Shadow step", Ctrl(Key.H)),
            new("faction_power", Powers, "Faction power", Ctrl(Key.A)),
            new("faction_power_auto", Powers, "Faction power auto-cast", CtrlShift(Key.A)),
            new("grand_spell", Powers, "Grand spell", CtrlShift(Key.G)),
            new("grand_spell_auto", Powers, "Grand spell auto-cast", CtrlShift(Key.H)),
            new("darkness", Powers, "Blinding dark", Ctrl(Key.T)),
            new("curse", Powers, "Curse of ruin", Ctrl(Key.R)),
            new("slumber", Powers, "Enchanted sleep", Ctrl(Key.Q)),
            new("ward", Powers, "Rune of warding", Ctrl(Key.O)),
            new("sabotage", Powers, "Sabotage", Ctrl(Key.N)),
            new("undermine", Powers, "Undermine a wall", Shift(Key.M)),
            new("climb", Powers, "Climb", Ctrl(Key.K)),
            new("cut_road", Powers, "Cut road", Ctrl(Key.D)),
            new("cave_in", Powers, "Bring down the roof", Shift(Key.N)),
            new("glamour", Powers, "Glamour", Ctrl(Key.L)),
            new("grow_forest", Powers, "Grow forest", Shift(Key.L)),
            new("fairy_path", Powers, "Fairy path", Ctrl(Key.P)),
            new("earth_wall", Powers, "Earth wall", Shift(Key.Y)),
            new("flood", Powers, "Flood", Ctrl(Key.Y)),
            new("ice_bridge", Powers, "Ice bridge", Shift(Key.Apostrophe)),
            new("bloom", Powers, "Dusk bloom", K(Key.Comma)),
        });
        return list.ToArray();
    }

    private static readonly Dictionary<string, HotkeyAction> ById = Actions.ToDictionary(a => a.Id);
    private static readonly Dictionary<string, KeyChord> Bound = new();
    /// <summary>Pressed chord to the chord its action started on (None: the key does nothing now). Null: all default.</summary>
    private static Dictionary<KeyChord, KeyChord>? _map;
    private static bool _useSaved;

    /// <summary>While the Hotkeys page waits for a key, keys are left alone so the page gets the one pressed.</summary>
    public static bool Capturing { get; set; }

    /// <summary>Raised after any key changes, so what shows keys can follow.</summary>
    public static event Action? Changed;

    /// <summary>Loads the saved keys (unless <paramref name="useSaved"/> is false). Called once, with the options.</summary>
    public static void Init(bool useSaved)
    {
        _useSaved = useSaved;
        Bound.Clear();
        if (useSaved)
        {
            var cfg = new ConfigFile();
            if (cfg.Load(File) == Error.Ok && cfg.HasSection("keys"))
                foreach (string id in cfg.GetSectionKeys("keys"))
                    if (ById.TryGetValue(id, out var action))
                    {
                        var chord = Clean(action, KeyChord.FromConfig((string)cfg.GetValue("keys", id, "")));
                        if (chord.Key != Key.None && chord != action.Default) Bound[id] = chord;
                    }
        }
        Rebuild();
    }

    public static HotkeyAction Action(string id) => ById[id];

    /// <summary>The key an action is on now.</summary>
    public static KeyChord Get(string id) => Bound.TryGetValue(id, out var c) ? c : ById[id].Default;

    /// <summary>Puts an action on a key (modifiers dropped where the action takes none). Escape is kept for backing out.</summary>
    public static bool Set(string id, KeyChord chord)
    {
        var action = ById[id];
        chord = Clean(action, chord);
        if (!CanBind(chord.Key)) return false;
        if (chord == action.Default) Bound.Remove(id);
        else Bound[id] = chord;
        Done();
        return true;
    }

    /// <summary>Puts one action back on the key it started on.</summary>
    public static void Reset(string id)
    {
        Bound.Remove(id);
        Done();
    }

    /// <summary>Every action back on the key it started on.</summary>
    public static void ResetDefaults()
    {
        Bound.Clear();
        Done();
    }

    /// <summary>How many actions are on a key other than the one they started on.</summary>
    public static int ChangedCount => Bound.Count;

    /// <summary>Whether a key can take an action: not Escape (it backs out of everything) or a modifier on its own.</summary>
    public static bool CanBind(Key key) =>
        key is not (Key.None or Key.Escape or Key.Shift or Key.Ctrl or Key.Alt or Key.Meta or Key.Capslock or Key.Numlock or Key.Unknown);

    private static KeyChord Clean(HotkeyAction action, KeyChord chord) =>
        action.Kind == HotkeyKind.Press ? chord : chord.Plain;

    /// <summary>The chords an action answers to: a control group's key alone and with Ctrl.</summary>
    private static IEnumerable<KeyChord> Chords(HotkeyAction action, KeyChord chord)
    {
        yield return chord;
        if (action.Kind == HotkeyKind.Group) yield return chord with { Ctrl = true };
    }

    /// <summary>Whether two actions on these keys would both answer one key press.</summary>
    private static bool Clash(HotkeyAction a, KeyChord ca, HotkeyAction b, KeyChord cb)
    {
        if (ca.Key != cb.Key) return false;
        // A held camera key works whatever modifiers are down, so it clashes with the same key pressed alone.
        if (a.Kind == HotkeyKind.Held || b.Kind == HotkeyKind.Held)
        {
            var other = a.Kind == HotkeyKind.Held ? cb : ca;
            return other is { Ctrl: false, Shift: false, Alt: false };
        }
        return Chords(a, ca).Any(x => Chords(b, cb).Contains(x));
    }

    /// <summary>The other actions on the same key as <paramref name="id"/>, in list order.</summary>
    public static List<HotkeyAction> Conflicts(string id)
    {
        var action = ById[id];
        var chord = Get(id);
        var found = new List<HotkeyAction>();
        foreach (var other in Actions)
            if (other.Id != id && Clash(action, chord, other, Get(other.Id))) found.Add(other);
        return found;
    }

    /// <summary>How many actions share a key with another.</summary>
    public static int ConflictCount => Actions.Count(a => Conflicts(a.Id).Count > 0);

    /// <summary>
    /// Whether the camera key of <paramref name="id"/> is held now. The arrow keys pan too, whatever is set.
    /// </summary>
    public static bool Held(string id) => Input.IsKeyPressed(Get(id).Key);

    /// <summary>The key a building or tool button names, for the action that started on <paramref name="key"/> alone.</summary>
    public static string TextFor(Key key)
    {
        foreach (var a in Actions)
            if (a.Kind == HotkeyKind.Press && a.Default == K(key)) return Get(a.Id).Text;
        return KeyText(key);
    }

    /// <summary>The chord a key event was pressed as.</summary>
    public static KeyChord ChordOf(InputEventKey e) =>
        new(e.Keycode != Key.None ? e.Keycode : e.PhysicalKeycode, e.CtrlPressed, e.ShiftPressed, e.AltPressed);

    private static readonly StringName Translated = "hotkey_translated";

    /// <summary>
    /// Turns a pressed key into the key its action started on, so the game's key handling does what the player
    /// set; returns false if the key does nothing now (the caller marks it handled). Each event is turned once.
    /// </summary>
    public static bool Translate(InputEventKey e)
    {
        if (_map == null || Capturing || e.HasMeta(Translated)) return true;
        e.SetMeta(Translated, true);
        var chord = ChordOf(e);
        bool groupKey = false;
        if (!_map.TryGetValue(chord, out var to))
        {
            // A control group's key with Ctrl (setting the group) when the group was put on that key alone.
            if (!chord.Ctrl || !_groupMap!.TryGetValue(chord.Plain, out to)) return true;
            groupKey = true;
        }
        if (to.Key == Key.None) return false;
        e.Keycode = to.Key;
        e.PhysicalKeycode = to.Key;
        e.CtrlPressed = groupKey || to.Ctrl;
        e.ShiftPressed = to.Shift;
        e.AltPressed = to.Alt;
        return true;
    }

    private static Dictionary<KeyChord, KeyChord>? _groupMap;

    private static void Rebuild()
    {
        if (Bound.Count == 0)
        {
            _map = _groupMap = null;
            return;
        }
        var map = new Dictionary<KeyChord, KeyChord>();
        var groups = new Dictionary<KeyChord, KeyChord>();
        // Each key goes to the first action on it, in list order; the Hotkeys page warns of the others.
        foreach (var a in Actions)
        {
            if (a.Kind == HotkeyKind.Held) continue;
            var now = Get(a.Id);
            map.TryAdd(now, a.Default);
            if (a.Kind == HotkeyKind.Group) groups.TryAdd(now, a.Default);
        }
        // A key an action left does nothing, unless another action is on it now.
        foreach (var a in Actions)
        {
            if (a.Kind == HotkeyKind.Held || Get(a.Id) == a.Default) continue;
            map.TryAdd(a.Default, KeyChord.None);
            if (a.Kind == HotkeyKind.Group) map.TryAdd(a.Default with { Ctrl = true }, KeyChord.None);
        }
        _map = map;
        _groupMap = groups;
    }

    private static void Done()
    {
        Rebuild();
        Save();
        Relabelled.Clear();
        Retie();
        Changed?.Invoke();
    }

    /// <summary>The key an action is on now, as it is written on a button: "Ctrl+V".</summary>
    public static string Text(string id) => Get(id).Text;

    private const string KeyPattern = @"(?:F\d{1,2}|Tab|Space|Delete|Del|PageUp|PageDown|PgUp|PgDn|Home|[A-Z0-9]|[;'/\\,.=\[\]-])";
    private const string ModPattern = @"(?:(?:Ctrl|Shift|Alt)\+)";

    /// <summary>
    /// A key named in a hint: in brackets or parentheses ("[U]", "(F4)"), after "press" ("press H"), or, anywhere,
    /// a key with Ctrl, Shift or Alt ("Ctrl+V") or a function key ("F9"). A bare letter elsewhere is a word, not a key.
    /// </summary>
    private static readonly Regex KeyName = new(
        $@"(?<=[\[(]|\b[Pp]ress ){ModPattern}*{KeyPattern}(?=[\])\s,.;:]|$)|(?<![\w+]){ModPattern}+{KeyPattern}(?![\w+])|(?<![\w+])F\d{{1,2}}(?![\w+])",
        RegexOptions.CultureInvariant);

    /// <summary>
    /// How hints write each key's starting chord, to its action: only keys pressed once (a letter or digit alone
    /// in a hint is more likely a count or a camera key's word than a group), with the short names hints use.
    /// </summary>
    private static readonly Dictionary<string, string> ByDefaultText = BuildByDefaultText();

    private static Dictionary<string, string> BuildByDefaultText()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var a in Actions)
            if (a.Kind == HotkeyKind.Press) map.TryAdd(a.Default.Text, a.Id);
        map.TryAdd("Delete", "cancel_plan");
        map.TryAdd("PageUp", "slice_raise");
        map.TryAdd("PageDown", "slice_lower");
        return map;
    }

    private static readonly Dictionary<string, string> Relabelled = new(StringComparer.Ordinal);

    /// <summary>
    /// A hint written with the keys actions start on ("Shield wall  [Ctrl+V]", "press H"), with each key named in it
    /// turned into the key its action is on now. Unchanged while every key is where it started.
    /// </summary>
    public static string Keys(string text)
    {
        if (Bound.Count == 0 || string.IsNullOrEmpty(text)) return text;
        if (Relabelled.TryGetValue(text, out var done)) return done;
        string result = KeyName.Replace(text, m =>
            ByDefaultText.TryGetValue(m.Value, out var id) && Bound.TryGetValue(id, out var now) ? now.Text : m.Value);
        if (Relabelled.Count > 2048) Relabelled.Clear(); // hints with counts in them change often
        Relabelled[text] = result;
        return result;
    }

    private sealed record TiedLabel(Control Control, string? Text, string? Tooltip);
    private static readonly List<TiedLabel> TiedLabels = new();

    /// <summary>
    /// Writes a control's text and tooltip, as set now with the starting keys, with the player's keys, and again
    /// whenever a key changes. For text that is set once; text set as the game goes goes through <see cref="Keys"/>.
    /// </summary>
    public static T Tie<T>(T control, bool text = true) where T : Control
    {
        var tied = new TiedLabel(control, !text ? null : control switch
        {
            Button b => b.Text,
            Label l => l.Text,
            _ => null,
        }, string.IsNullOrEmpty(control.TooltipText) ? null : control.TooltipText);
        TiedLabels.Add(tied);
        Apply(tied);
        return control;
    }

    /// <summary>Whether a hint names a key that an action starts on.</summary>
    public static bool NamesKey(string? text)
    {
        if (string.IsNullOrEmpty(text)) return false;
        foreach (Match m in KeyName.Matches(text))
            if (ByDefaultText.ContainsKey(m.Value)) return true;
        return false;
    }

    /// <summary>
    /// Ties (<see cref="Tie"/>) every button and label under <paramref name="root"/> whose text or tooltip names a key,
    /// as they are when it is built. Text the game changes as it goes must still go through <see cref="Keys"/> where it is set.
    /// </summary>
    public static void TieAll(Node root)
    {
        foreach (var child in root.GetChildren())
        {
            if (child is Control c)
            {
                string? text = c switch { Button b => b.Text, Label l => l.Text, _ => null };
                if (NamesKey(text) || NamesKey(c.TooltipText)) Tie(c);
            }
            TieAll(child);
        }
    }

    private static void Apply(TiedLabel tied)
    {
        if (tied.Text != null)
        {
            if (tied.Control is Button b) b.Text = Keys(tied.Text);
            else if (tied.Control is Label l) l.Text = Keys(tied.Text);
        }
        if (tied.Tooltip != null) tied.Control.TooltipText = Keys(tied.Tooltip);
    }

    private static void Retie()
    {
        TiedLabels.RemoveAll(t => !GodotObject.IsInstanceValid(t.Control));
        foreach (var t in TiedLabels) Apply(t);
    }

    private static void Save()
    {
        if (!_useSaved) return;
        var cfg = new ConfigFile();
        foreach (var a in Actions)
            if (Bound.TryGetValue(a.Id, out var c)) cfg.SetValue("keys", a.Id, c.ToConfig());
        cfg.Save(File);
    }

    /// <summary>A key as it is written on a button.</summary>
    public static string KeyText(Key key) => key switch
    {
        Key.Semicolon => ";",
        Key.Apostrophe => "'",
        Key.Slash => "/",
        Key.Backslash => "\\",
        Key.Comma => ",",
        Key.Period => ".",
        Key.Minus => "-",
        Key.Equal => "=",
        Key.Bracketleft => "[",
        Key.Bracketright => "]",
        Key.Quoteleft => "`",
        Key.Pageup => "PgUp",
        Key.Pagedown => "PgDn",
        Key.Delete => "Del",
        >= Key.Key0 and <= Key.Key9 => ((int)(key - Key.Key0)).ToString(CultureInfo.InvariantCulture),
        _ => OS.GetKeycodeString(key),
    };

    /// <summary>The keys, for scripted checks.</summary>
    public static string Describe() => string.Create(CultureInfo.InvariantCulture,
        $"hotkeys_changed={ChangedCount} hotkey_conflicts={ConflictCount} hotkey_pause={Get("pause").ToConfig()}");
}
