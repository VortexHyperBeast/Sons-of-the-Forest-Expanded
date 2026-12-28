using Sons.Gui;
using Sons.Gui.Input;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// "E  Put into the inventory" at the bottom right. Key picture and letters are copies of the game's own, so it changes to the gamepad's button
/// by itself and shows a key the player has changed.
/// </summary>
internal static class StorePrompt
{
    private const string Pattern = "screen.take";
    private const string KeyName = "default/Take"; // The same action as in the pattern: E, or A on a gamepad, pressed shortly.
    private const float Right = 70f;
    private const float Bottom = 260f; // Above health and stamina, on a screen 1080 high.
    private const float KeySize = 54f;
    private const float Gap = 14f;
    private const string Offer = "Put in inventory";
    private const string Full = "There is already a Knight V in your inventory";

    private static GameObject _root;
    private static RectTransform _icon;
    private static TextMeshProUGUI _text;
    private static bool _offer;

    public static bool Visible => _root != null && _root.activeSelf;

    public static void Build()
    {
        if (_root != null)
            UnityEngine.Object.Destroy(_root);
        _root = new GameObject("Expanded prompt") { layer = LayerMask.NameToLayer("UI") };
        _root.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, 1080f);
        scaler.matchWidthOrHeight = 1f;

        var letters = HudGui.Instance._inventoryItemInfoView._leftClickText;
        _text = UnityEngine.Object.Instantiate(letters.gameObject, _root.transform).GetComponent<TextMeshProUGUI>();
        _text.gameObject.SetActive(true);
        _text.enableAutoSizing = false;
        _text.enableWordWrapping = false;
        _text.overflowMode = TextOverflowModes.Overflow;
        _text.fontSize = 28f;
        _text.alignment = TextAlignmentOptions.MidlineRight;
        _text.raycastTarget = false;
        Place(_text.rectTransform, Right, 800f);

        _icon = CopyIcon();
        CoreLog.Info($"knight v: the prompt is built, key {(_icon == null ? "as letters, the game's picture was not found" : "as the game's picture")}");
    }

    private static RectTransform CopyIcon()
    {
        var pattern = UiManager._instance == null ? null : UiManager._instance.FindElement(Pattern, null);
        var icon = pattern?._target == null ? null : pattern._target.GetComponentInChildren<DynamicInputIcon>(true);
        var from = icon == null ? null : icon.GetComponent<RectTransform>();
        if (from == null)
            return null;
        var copy = UnityEngine.Object.Instantiate(icon.gameObject, _root.transform);
        copy.SetActive(true);
        var rect = copy.GetComponent<RectTransform>();
        var size = MathF.Max(from.rect.width, from.rect.height);
        var (anchor, whole) = (new Vector2(1f, 0f), size > 1f ? size : KeySize);
        rect.anchorMin = rect.anchorMax = anchor;
        rect.pivot = new Vector2(1f, 0.5f);
        rect.sizeDelta = new Vector2(whole, whole);
        rect.localRotation = Quaternion.identity;
        rect.localScale = Vector3.one * (KeySize / whole);
        return rect;
    }

    private static void Place(RectTransform rect, float right, float width)
    {
        rect.anchorMin = rect.anchorMax = new Vector2(1f, 0f);
        rect.pivot = new Vector2(1f, 0.5f);
        rect.localScale = Vector3.one;
        rect.localRotation = Quaternion.identity;
        rect.sizeDelta = new Vector2(width, KeySize);
        rect.anchoredPosition = new Vector2(-right, Bottom);
    }

    public static void Show(bool offer)
    {
        if (_root == null)
            return;
        _offer = offer;
        var key = Sons.Input.InputSystem.IsGamePad ? "A" : "E";
        _text.text = !offer ? Full : _icon == null ? $"[{key}]  {Offer}" : Offer;
        if (_icon != null)
        {
            _icon.gameObject.SetActive(offer);
            _icon.anchoredPosition = new Vector2(-Right - _text.preferredWidth - Gap, Bottom);
        }

        _root.SetActive(true);
    }

    public static void Hide()
    {
        if (Visible)
            _root.SetActive(false);
    }

    /// <summary>The game's own action, so it is silent while a menu, the inventory or the chat has the keys.</summary>
    public static bool Pressed()
    {
        if (!Visible || !_offer)
            return false;
        InputAction action = Sons.Input.InputSystem.GetInputActionFromName(KeyName);
        return action != null && action.WasPerformedThisFrame();
    }

    public static string Describe() => !Visible ? "(not to be seen)" : $"\"{_text.text}\" {(_icon != null && _icon.gameObject.activeSelf ? "with the key's picture" : "without a picture")}";
}
