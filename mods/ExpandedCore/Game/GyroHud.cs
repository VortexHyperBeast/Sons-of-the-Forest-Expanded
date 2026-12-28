using Sons.Gui.Input;
using SUI;
using UnityEngine;
using UnityEngine.InputSystem;
using GameInput = Sons.Input.InputSystem;

namespace ExpandedCore;

/// <summary>A few lines above the middle of the bottom of the screen, the game's own sign for "take", and the names of buttons.</summary>
internal static class GyroHud
{
    private const string PanelName = "ExpandedGyro";
    private static readonly Dictionary<string, string> Names = new();
    private static SLabelOptions _label;
    private static GameObject _panel;
    private static string _shown = "";
    private static string _wanted = "";
    private static bool _namesForPad;
    private static GameObject _sign;
    private static Vector3? _signAt;

    /// <summary>What the lines say right now, for tests.</summary>
    public static string Shown => _shown;

    public static void Build()
    {
        if (_panel != null)
            return;
        var panel = global::SUI.SUI.RegisterNewPanel(PanelName);
        panel.Anchor(AnchorType.BottomCenter);
        panel.Pivot(0.5f, 0f);
        panel.Size(1100f, 150f);
        panel.Position(0f, 130f);
        panel.Background(false);
        _label = global::SUI.SUI.SLabel;
        _label.RichText("");
        _label.FontSize(22);
        _label.Alignment(TMPro.TextAlignmentOptions.Bottom);
        _label.Dock(EDockType.Fill);
        panel.Add(_label);
        _panel = panel.Root;
        _panel.SetActive(false);
        _shown = "";

        _sign = new GameObject("ExpandedGyroSign");
        _sign.SetActive(false);
        var link = _sign.AddComponent<LinkUiElement>();
        link._applyText = link._applyTexture = link._applyMaterial = false;
        link._maxDistance = 12f;
        link._worldSpaceOffset = Vector3.zero;
        link.SetId("screen.take", false);
    }

    /// <summary>For this frame. Without it the lines go away.</summary>
    public static void Say(string text) => _wanted = text;

    /// <summary>The sign with the button for "take" at this place, for this frame.</summary>
    public static void Sign(Vector3 at) => _signAt = at;

    public static void Update()
    {
        if (_panel == null)
            return;
        if (_wanted != _shown)
        {
            _shown = _wanted;
            if (_shown != "")
                _label.RichText(_shown);
            _panel.SetActive(_shown != "");
        }

        if (_sign != null)
        {
            if (_signAt is { } place)
                _sign.transform.position = place;
            if (_sign.activeSelf != _signAt.HasValue)
                _sign.SetActive(_signAt.HasValue);
        }

        _wanted = "";
        _signAt = null;
    }

    public static void Hide()
    {
        _wanted = "";
        _signAt = null;
        Update();
    }

    /// <summary>The name of the button, for the keyboard or the gamepad, whichever is used.</summary>
    public static string Key(InputAction action)
    {
        if (_namesForPad != GameInput.IsGamePad)
        {
            _namesForPad = GameInput.IsGamePad;
            Names.Clear();
        }

        if (!Names.TryGetValue(action.name, out var name))
            Names[action.name] = name = Find(action, _namesForPad);
        return $"<b>[{name}]</b>";
    }

    /// <summary>The player may have changed the buttons in the meantime.</summary>
    public static void ForgetKeys() => Names.Clear();

    private static string Find(InputAction action, bool pad)
    {
        var bindings = action.bindings;
        for (var i = 0; i < bindings.Count; i++)
        {
            var path = bindings[i].effectivePath ?? "";
            var fits = pad ? path.StartsWith("<Gamepad>") || path.StartsWith("<XInput") : path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>");
            if (!fits)
                continue;
            var name = InputActionRebindingExtensions.GetBindingDisplayString(action, i, (InputBinding.DisplayStringOptions)0);
            if (!string.IsNullOrEmpty(name))
                return name;
        }

        return action.name;
    }
}
