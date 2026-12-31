namespace ExpandedCore;

/// <summary>One thing a player can press.</summary>
/// <param name="Setting">The entry of the settings that holds its key, so that the key that is really set is shown. Null: the game's own action.</param>
/// <param name="Keyboard">Around the key's name, such as "{0} twice".</param>
/// <param name="Pad">The buttons on a gamepad, {0} for the game's own action. Null: there is none.</param>
/// <param name="Action">The game's own action ("Take"), whose key and button are read from the game.</param>
/// <param name="ActionPad">What that action usually is, when the game does not name it.</param>
public sealed record Control(string Id, string What, string Setting = null, string Keyboard = "{0}", string Pad = null, string Action = null, string ActionKey = null, string ActionPad = null);

/// <summary>
/// The one list of all keys and buttons of the mod, for the help page. Who changes a gamepad button in a feature changes it here too;
/// a key of the keyboard is read from the settings, so only a new one has to be added.
/// </summary>
public static class Controls
{
    public static readonly Control[] All =
    {
        new("help", "Open this help page", "help_key", Pad: "Help in the pause menu"),
        new("hold_fire", "Virginia: hold your fire, or shoot again", "hold_fire_key", Pad: "Look at her, hold LB"),
        new("kelvin_list", "Kelvin's list, next to him", "kelvin_key", Pad: "Hold LB"),
        new("call_allies", "Call your allies", "call_key", "{0} twice", "Hold the left stick in the big map"),
        new("map_key", "Open the big map, GPS in your hand", "map_key", Pad: "Hold View"),
        new("ping", "Show a place to your friends", "show_place_key", Pad: "Hold RB, right stick in the big map"),
        new("go_to_friend", "Newcomers: go to a friend", "show_place_key", Pad: "Hold RB"),
        new("goggles", "Goggles: night vision or thermal", "goggle_key", Pad: "LB + RB"),
        new("torch", "Torch in or out of the left hand", "torch_key", Pad: "Choose it in the inventory"),
        new("storage_take", "Fetch what is missing from storage", "storage_take_key", Pad: "Press left stick, hold RB to build"),
        new("storage_next", "Next recipe from storage", "storage_other_key", Pad: "Press right stick"),
        new("cart_open", "Open a cart", Pad: "{0}", Action: "Use", ActionKey: "E", ActionPad: "A"),
        new("event_crate", "Open the crate of an event", Pad: "{0}", Action: "Use", ActionKey: "E", ActionPad: "A"),
        new("trade", "Trade with the one with the bag", Pad: "{0}", Action: "Use", ActionKey: "E", ActionPad: "A"),
        new("knight_store", "Put the Knight V into your inventory", Pad: "{0}", Action: "Take", ActionKey: "E", ActionPad: "A"),
        new("gyro_seat", "Get into the gyrocopter", Pad: "{0}", Action: "Take", ActionKey: "E", ActionPad: "A"),
        new("gyro_up", "In the air: more power", Pad: "{0}", Action: "PrimaryAction", ActionKey: "Left mouse", ActionPad: "RT"),
        new("gyro_down", "In the air: less power", Pad: "{0}", Action: "SecondaryAction", ActionKey: "Right mouse", ActionPad: "LT"),
        new("gyro_out", "Get off the gyrocopter, in the air hold it", Pad: "{0}", Action: "Drop", ActionKey: "G", ActionPad: "B"),
        new("gyro_repair", "Repair the gyrocopter with Duct Tape", Pad: "{0}, short", Action: "Reload", ActionKey: "R", ActionPad: "X"),
        new("gyro_away", "Take the gyrocopter down", Keyboard: "Hold {0}", Pad: "Hold {0}", Action: "Place", ActionKey: "X", ActionPad: "X"),
        new("printer_next", "At the laptop: next printer", Pad: "{0}", Action: "Place", ActionKey: "X", ActionPad: "X"),
        new("report", "Save a bug report", "report_key"),
    };

    public static Control Find(string id) => Array.Find(All, c => c.Id == id) ?? throw new ArgumentException($"no control {id}");

    private static readonly Dictionary<string, string> Names = new(StringComparer.OrdinalIgnoreCase)
    {
        ["<Gamepad>/buttonSouth"] = "A", ["<Gamepad>/buttonEast"] = "B", ["<Gamepad>/buttonWest"] = "X", ["<Gamepad>/buttonNorth"] = "Y",
        ["<Gamepad>/leftShoulder"] = "LB", ["<Gamepad>/rightShoulder"] = "RB", ["<Gamepad>/leftTrigger"] = "LT", ["<Gamepad>/rightTrigger"] = "RT",
        ["<Gamepad>/leftStickPress"] = "Left stick", ["<Gamepad>/rightStickPress"] = "Right stick", ["<Gamepad>/start"] = "Menu", ["<Gamepad>/select"] = "View",
        ["<Gamepad>/dpad/up"] = "D-pad up", ["<Gamepad>/dpad/down"] = "D-pad down", ["<Gamepad>/dpad/left"] = "D-pad left", ["<Gamepad>/dpad/right"] = "D-pad right",
        ["<Mouse>/leftButton"] = "Left mouse", ["<Mouse>/rightButton"] = "Right mouse", ["<Mouse>/middleButton"] = "Middle mouse",
        ["<Keyboard>/escape"] = "Esc", ["<Keyboard>/space"] = "Space", ["<Keyboard>/enter"] = "Enter", ["<Keyboard>/tab"] = "Tab", ["<Keyboard>/capsLock"] = "Caps Lock",
        ["<Keyboard>/leftShift"] = "Left Shift", ["<Keyboard>/rightShift"] = "Right Shift", ["<Keyboard>/leftCtrl"] = "Left Ctrl", ["<Keyboard>/rightCtrl"] = "Right Ctrl",
        ["<Keyboard>/leftAlt"] = "Left Alt", ["<Keyboard>/rightAlt"] = "Right Alt", ["<Keyboard>/pageUp"] = "Page Up", ["<Keyboard>/pageDown"] = "Page Down",
        ["<Keyboard>/upArrow"] = "Up arrow", ["<Keyboard>/downArrow"] = "Down arrow", ["<Keyboard>/leftArrow"] = "Left arrow", ["<Keyboard>/rightArrow"] = "Right arrow",
    };

    /// <summary>What a player calls the button of such a path. Null: nothing is set.</summary>
    public static string NameOf(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
            return null;
        if (Names.TryGetValue(path, out var name))
            return name;
        var last = path.Split('/')[^1];
        if (last.Length == 0)
            return null;
        if (last.StartsWith("numpad", StringComparison.OrdinalIgnoreCase) && last.Length > 6)
            return $"Num {last[6..]}";
        return last.Length <= 3 ? last.ToUpperInvariant() : char.ToUpperInvariant(last[0]) + last[1..];
    }

    /// <summary>The text on the button's plate.</summary>
    /// <param name="keyOf">The path of the key by the name of its setting.</param>
    /// <param name="actionOf">The name of the button of the game's own action, null when it does not say.</param>
    /// <returns>Null: there is no such button here.</returns>
    public static string Text(Control control, bool pad, Func<string, string> keyOf, Func<string, bool, string> actionOf)
    {
        if (control.Action != null)
            return string.Format(pad ? control.Pad : control.Keyboard, actionOf(control.Action, pad) ?? (pad ? control.ActionPad : control.ActionKey));
        if (pad)
            return control.Pad;
        return NameOf(keyOf(control.Setting)) is { } key ? string.Format(control.Keyboard, key) : "Not set";
    }
}
