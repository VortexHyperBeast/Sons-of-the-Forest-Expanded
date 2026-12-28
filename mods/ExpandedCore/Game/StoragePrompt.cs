using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>One line at the bottom of the inventory: what can be crafted with things from storage, and which key fetches them.</summary>
internal static class StoragePrompt
{
    private const float FromBottom = 74f, Wide = 1100f, High = 46f;

    private static GameObject _root;
    private static RectTransform _panel;
    private static Text _text;
    private static string _shown = "";

    public static bool Visible => _root != null && _root.activeSelf;

    public static void Build()
    {
        if (_root != null)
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

    public static void Show(string what, int which, int of)
    {
        if (_root == null)
            return;
        var pad = Sons.Input.InputSystem.IsGamePad;
        var text = $"[{(pad ? "Left stick" : KeyOf(Settings.StorageKey))}]  {what}";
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
        if (Visible)
            _root.SetActive(false);
    }

    private static string KeyOf(RedLoader.Preferences.KeybindConfigEntry key) => key.Value.ToString().ToUpperInvariant();

    public static bool TakePressed() => Pressed(Settings.StorageKey) || Gamepad.current is { } pad && pad.leftStickButton.wasPressedThisFrame;

    public static bool NextPressed() => Pressed(Settings.StorageNextKey) || Gamepad.current is { } pad && pad.rightStickButton.wasPressedThisFrame;

    private static bool Pressed(RedLoader.Preferences.KeybindConfigEntry key) => key.TriggeredThisFrame();

    public static string Describe() => Visible ? $"\"{_shown}\"" : "(not to be seen)";
}
