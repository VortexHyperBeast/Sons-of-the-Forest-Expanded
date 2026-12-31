using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>One line at the bottom: what can be crafted, cooked or built with things from storage, and which key fetches them.</summary>
internal static class StoragePrompt
{
    private const float FromBottom = 74f, Wide = 1100f, High = 46f;

    /// <summary>Outside of the inventory a press of the left stick is running, so there it has to be held.</summary>
    private const float HoldStick = 0.6f;

    private static GameObject _root;
    private static RectTransform _panel;
    private static Text _text;
    private static string _shown = "";
    private static bool _take, _next, _hold;
    private static float _heldSince = float.MaxValue;

    /// <summary>Our own value, for <see cref="IFeature.Rest"/>: <see cref="Visible"/> asks the game.</summary>
    public static bool IsShown { get; private set; }

    public static bool Visible => _root != null && _root.activeSelf;

    public static void Build()
    {
        if (_root != null || Server.IsDedicated)
            return;
        _root = new GameObject("Expanded storage prompt") { layer = LayerMask.NameToLayer("UI") };
        _root.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 880;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
        _panel = MapArt.Panel(_root.transform, "back", new Color(0.1f, 0.095f, 0.085f, 0.85f), 0f, FromBottom - 540f, Wide, High, 12f).rectTransform;
        _text = MapArt.Words(_root.transform, "text", "", 24, ItemWindow.Words, 0f, FromBottom - 540f, Wide, High, TextAnchor.MiddleCenter);
    }

    public static void Show(string what, int which, int of, bool hold = false)
    {
        if (_root == null)
            return;
        _hold = hold;
        IsShown = true;
        var pad = Sons.Input.InputSystem.IsGamePad;
        var text = $"[{(pad ? hold ? "Hold left stick" : "Left stick" : KeyOf(Settings.StorageKey))}]  {what}";
        if (of > 1)
            text += $"     [{(pad ? "Right stick" : KeyOf(Settings.StorageNextKey))}]  {which + 1} of {of}";
        if (text != _shown)
        {
            _text.text = _shown = text;
            _panel.sizeDelta = new Vector2(_text.preferredWidth + 50f, High);
        }

        if (!_root.activeSelf)
            _root.SetActive(true);
    }

    public static void Hide()
    {
        _take = _next = IsShown = false;
        _heldSince = float.MaxValue;
        if (Visible)
            _root.SetActive(false);
    }

    private static string KeyOf(RedLoader.KeybindConfigEntry key) => (key.Value ?? "").Split('/')[^1].ToUpperInvariant();

    /// <summary>The keys of the keyboard call these at any time, so they only count while the line is there.</summary>
    public static void TakeKey() => _take = Visible;

    public static void NextKey() => _next = Visible;

    public static bool TakePressed() => Once(ref _take) || StickPressed();

    private static bool StickPressed()
    {
        if (Gamepad.current is not { } pad)
            return false;
        if (!_hold)
            return pad.leftStickButton.wasPressedThisFrame;
        if (!pad.leftStickButton.isPressed)
            _heldSince = float.MaxValue;
        else if (pad.leftStickButton.wasPressedThisFrame)
            _heldSince = Time.realtimeSinceStartup;
        if (Time.realtimeSinceStartup - _heldSince < HoldStick)
            return false;
        _heldSince = float.MaxValue;
        return true;
    }

    public static bool NextPressed() => Once(ref _next) || Gamepad.current is { } pad && pad.rightStickButton.wasPressedThisFrame;

    private static bool Once(ref bool pressed)
    {
        var was = pressed;
        pressed = false;
        return was;
    }

    public static string Describe() => Visible ? $"\"{_shown}\"" : "(not to be seen)";
}
