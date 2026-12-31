using Sons.Gui.Input;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using GameInput = Sons.Input.InputSystem;
using Object = UnityEngine.Object;

namespace ExpandedCore;

/// <summary>A few lines above the middle of the bottom of the screen, the game's own sign for "take", and the names of buttons.</summary>
internal static class GyroHud
{
    private const float FromBottom = 170f;
    private static readonly Dictionary<string, string> Names = new();
    private static Text _label;
    private static RectTransform _back;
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
        if (_panel != null || Server.IsDedicated)
            return;
        _panel = new GameObject("Expanded gyro text") { layer = LayerMask.NameToLayer("UI") };
        _panel.SetActive(false);
        Object.DontDestroyOnLoad(_panel);
        var canvas = _panel.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 880;
        var scaler = _panel.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
        // Dark behind it: white letters alone cannot be read over snow and clouds.
        _back = MapArt.Panel(_panel.transform, "back", new Color(0.1f, 0.095f, 0.085f, 0.75f), 0f, FromBottom - 540f, 900f, 46f, 12f).rectTransform;
        _label = MapArt.Words(_panel.transform, "text", "", 24, ItemWindow.Words, 0f, FromBottom - 540f, 900f, 46f, TextAnchor.MiddleCenter);
        _label.supportRichText = true;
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
            {
                _label.text = _shown;
                _back.sizeDelta = new Vector2(_label.preferredWidth + 50f, _label.preferredHeight + 18f);
            }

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
            var name = InputActionRebindingExtensions.GetBindingDisplayString(action, i, InputBinding.DisplayStringOptions.DontIncludeInteractions);
            if (!string.IsNullOrEmpty(name))
                return name;
        }

        return action.name;
    }
}
