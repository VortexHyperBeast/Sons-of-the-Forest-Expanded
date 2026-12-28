using Sons.Input;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// A window with things in squares, for the carts and for trading. Like the big map it only asks where the cursor is, so mouse and
/// gamepad go the same way. Places are in units of a screen 1080 high, from its middle. While it is open the player's controls rest.
/// </summary>
internal sealed class ItemWindow
{
    public const float Cell = 134f, Step = 142f;
    private const float High = 1080f;
    private const float LongestLetGo = 1.5f;
    private const float RepeatAfter = 0.4f, RepeatEvery = 0.09f;
    private const float MessageTime = 4f;

    /// <summary>What the player does in one frame, no matter with what.</summary>
    public struct Hands
    {
        public Vector2 Cursor;
        public bool Press, Hold, All, Cancel;
        public int Scroll, TabStep;
    }

    public sealed class Button
    {
        public string Name;
        public Rect Area;
        public Action Click;
        public Image Back;
        public Text Text;
        public Func<bool> Chosen;
    }

    public sealed class Slot
    {
        public Rect Area;
        public Image Back;
        public RawImage Icon;
        public Text Count, Price, Label;
        public int Item;
    }

    public static readonly Color Edge = new(0.25f, 0.22f, 0.18f), Words = new(0.93f, 0.91f, 0.86f), Quiet = new(0.65f, 0.62f, 0.56f), Gold = new(1f, 0.78f, 0.35f);
    private static readonly Color Ground = new(0.1f, 0.095f, 0.085f, 0.97f), Normal = new(0.18f, 0.17f, 0.15f), Over = new(0.32f, 0.29f, 0.24f), Picked = new(0.7f, 0.42f, 0.15f);

    private readonly float _width, _height;
    private readonly GameObject _root;
    private readonly Text _hint;
    private readonly RawImage _cursor;
    private readonly List<Button> _buttons = new();
    private readonly List<Slot> _slots = new();
    private readonly Queue<Hands> _pretended = new();
    private readonly Dictionary<IntPtr, Color> _tints = new();
    private bool _letGo, _pad;
    private Vector2 _at, _lastMouse;
    private float _closedAt, _nextRepeat, _messageUntil;
    private string _message;
    private int _openedIn;

    /// <summary>In the world of the canvas: add texts and pictures here.</summary>
    public RectTransform Body { get; }

    public bool IsOpen { get; private set; }

    /// <summary>Also just after closing, until the buttons are let go.</summary>
    public bool IsBusy => IsOpen || _letGo;

    public string Hint => _hint.text;

    /// <summary>Slow: once, before it is needed.</summary>
    public ItemWindow(string name, float width, float height, int order)
    {
        (_width, _height) = (width, height);
        // Off while it is built, so that nothing takes the player's controls yet.
        _root = new GameObject(name) { layer = 5 };
        _root.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = order;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, High);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
        var mouse = _root.AddComponent<InputCursorState>();
        mouse._enabled = true;
        mouse._hardwareCursor = true;
        mouse._priority = 100;
        _root.AddComponent<InputActionMapState>()._applyState = InputState.Console;

        MapArt.Picture(_root.transform, "dark", MapArt.Plain, new Color(0f, 0f, 0f, 0.45f), 0f, 0f, 6000f, 3000f);
        Body = MapArt.Box(_root.transform, "body", 0f, 0f, width, height);
        MapArt.Panel(Body, "edge", Edge, 0f, 0f, width + 8f, height + 8f, 24f);
        MapArt.Panel(Body, "back", Ground, 0f, 0f, width, height, 22f);
        _hint = MapArt.Words(Body, "hint", "", 21, Quiet, 0f, 23f - height / 2f, width, 34f, TextAnchor.MiddleCenter);
        _cursor = MapArt.Symbol(Body, "cursor", Symbols.Find("cursor"), Color.white, 0f, 0f, 44f);
        _cursor.rectTransform.pivot = new Vector2(0.15f, 0.93f);
    }

    /// <summary>After everything else is in the window.</summary>
    public void Finish() => _cursor.transform.SetAsLastSibling();

    public Slot AddSlot(float x, float y)
    {
        var back = MapArt.Panel(Body, "slot", Normal, x, y, Cell, Cell, 12f);
        var slot = new Slot
        {
            Area = new Rect(x - Cell / 2f, y - Cell / 2f, Cell, Cell),
            Back = back,
            Icon = MapArt.Picture(back.transform, "icon", MapArt.Plain, Color.white, 0f, 14f, 84f, 84f),
            Count = MapArt.Words(back.transform, "count", "", 24, Words, 0f, 46f, Cell - 16f, 30f, TextAnchor.MiddleRight, true),
            Price = MapArt.Words(back.transform, "price", "", 22, Gold, 0f, 46f, Cell - 16f, 30f, TextAnchor.MiddleLeft, true),
            Label = MapArt.Words(back.transform, "label", "", 16, Quiet, 0f, -50f, Cell - 8f, 26f, TextAnchor.MiddleCenter),
        };
        slot.Icon.gameObject.SetActive(false);
        _slots.Add(slot);
        return slot;
    }

    public Button AddButton(string name, string text, float x, float y, float width, Action click, Func<bool> chosen = null)
    {
        const float high = 54f;
        var back = MapArt.Panel(Body, name, Normal, x, y, width, high, 12f);
        var button = new Button { Name = name, Area = new Rect(x - width / 2f, y - high / 2f, width, high), Click = click, Back = back, Chosen = chosen, Text = MapArt.Words(back.transform, "text", text, 24, Words, 0f, 0f, width, high, TextAnchor.MiddleCenter) };
        _buttons.Add(button);
        return button;
    }

    // ---- opening and closing ----

    public void Open(Vector2 cursor)
    {
        (IsOpen, _letGo, _message) = (true, false, null);
        _pad = Sons.Input.InputSystem.IsGamePad;
        _at = cursor;
        _lastMouse = UnityEngine.Input.mousePosition;
        _pretended.Clear();
        _openedIn = Time.frameCount;
        _root.SetActive(true);
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        (IsOpen, _letGo) = (false, true);
        _closedAt = Time.unscaledTime;
        Body.gameObject.SetActive(false);
    }

    public void CloseNow()
    {
        Close();
        _letGo = false;
        if (_root == null)
            return;
        _root.SetActive(false);
        Body.gameObject.SetActive(true);
    }

    public void Say(string message) => (_message, _messageUntil) = (message, Time.unscaledTime + MessageTime);

    /// <returns>What the player does now, null while there is nothing to do.</returns>
    public Hands? Next()
    {
        if (!IsOpen)
        {
            var (keys, pad) = (Keyboard.current, Gamepad.current);
            // Otherwise the press that closed it would open the game's menu, or make the player crouch.
            var held = (keys != null && (keys.escapeKey.isPressed || keys.eKey.isPressed)) || (pad != null && (pad.buttonEast.isPressed || pad.buttonSouth.isPressed)) || UnityEngine.Input.GetMouseButton(0);
            if (!held || Time.unscaledTime - _closedAt > LongestLetGo)
                CloseNow();
            return null;
        }

        // The press that opened it would also close it, or take something.
        if (Time.frameCount == _openedIn)
            return null;
        if (_pretended.Count == 0)
            return ReadHands();
        var hands = _pretended.Dequeue();
        _at = hands.Cursor;
        return hands;
    }

    // ---- the hands ----

    private Hands ReadHands()
    {
        var hands = new Hands();
        var (pad, keys) = (Gamepad.current, Keyboard.current);
        if (pad != null)
        {
            var move = new Vector2(pad.leftStick.x.ReadValue(), pad.leftStick.y.ReadValue());
            var step = new Vector2(One(pad.dpad.right) - One(pad.dpad.left), One(pad.dpad.up) - One(pad.dpad.down));
            hands.Press = pad.buttonSouth.wasPressedThisFrame;
            hands.Hold = pad.buttonSouth.isPressed;
            hands.All = pad.buttonWest.wasPressedThisFrame;
            hands.Cancel = pad.buttonEast.wasPressedThisFrame;
            hands.TabStep = One(pad.rightShoulder) - One(pad.leftShoulder);
            hands.Scroll = One(pad.leftTrigger) - One(pad.rightTrigger);
            if (move.magnitude > 0.2f)
                _at += move * (move.magnitude * 1100f * Time.unscaledDeltaTime);
            if (step != Vector2.zero)
                _at = Nearest(_at + step * Step);
            if (move.magnitude > 0.2f || step != Vector2.zero || hands.Press || hands.All || hands.TabStep != 0 || hands.Scroll != 0)
                _pad = true;
        }

        Vector2 mouse = UnityEngine.Input.mousePosition;
        if (mouse != _lastMouse || UnityEngine.Input.GetMouseButtonDown(0) || UnityEngine.Input.GetMouseButtonDown(1))
            _pad = false;
        _lastMouse = mouse;
        if (!_pad)
        {
            _at = (mouse - new Vector2(Screen.width, Screen.height) / 2f) * (High / Screen.height) / Body.localScale.x;
            hands.Press |= UnityEngine.Input.GetMouseButtonDown(0);
            hands.Hold |= UnityEngine.Input.GetMouseButton(0);
            hands.All |= UnityEngine.Input.GetMouseButtonDown(1);
            hands.Scroll += Math.Sign(UnityEngine.Input.mouseScrollDelta.y);
        }

        if (keys != null)
            hands.Cancel |= keys.escapeKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame;
        _at = new Vector2(Mathf.Clamp(_at.x, -_width / 2f, _width / 2f), Mathf.Clamp(_at.y, -_height / 2f, _height / 2f));
        hands.Cursor = _at;
        return hands;
    }

    private static int One(UnityEngine.InputSystem.Controls.ButtonControl button) => button.wasPressedThisFrame ? 1 : 0;

    /// <summary>The D-pad goes from one thing to the next.</summary>
    private Vector2 Nearest(Vector2 to) => _slots.Select(s => s.Area.center).Concat(_buttons.Select(b => b.Area.center)).OrderBy(p => (p - to).sqrMagnitude).First();

    /// <summary>One press moves one, holding moves more and more, the other button moves all.</summary>
    /// <returns>The place with something in it, and how many of it. Buttons do their work here and give null.</returns>
    public (Slot Slot, int Count)? Pick(Hands hands)
    {
        var slot = _slots.FirstOrDefault(s => s.Item != 0 && s.Area.Contains(hands.Cursor));
        var now = Time.unscaledTime;
        if (hands.All && slot != null)
            return (slot, int.MaxValue);
        if (hands.Press)
        {
            _nextRepeat = now + RepeatAfter;
            if (slot != null)
                return (slot, 1);
            _buttons.FirstOrDefault(b => b.Back.gameObject.activeSelf && b.Area.Contains(hands.Cursor))?.Click();
        }
        else if (hands.Hold && slot != null && now >= _nextRepeat)
        {
            _nextRepeat = now + RepeatEvery;
            return (slot, 1);
        }

        return null;
    }

    // ---- drawing ----

    /// <param name="item">0: nothing.</param>
    public static void Fill(Slot slot, int item, string count, string price = "")
    {
        SetText(slot.Count, item == 0 ? "" : count);
        SetText(slot.Price, item == 0 ? "" : price);
        if (slot.Item == item)
            return;
        slot.Item = item;
        var icon = item == 0 ? null : CartItems.IconOf(item);
        SetActive(slot.Icon.gameObject, icon != null || item == TradeGoods.Hint);
        if (item == TradeGoods.Hint)
        {
            MapArt.SetSymbol(slot.Icon, Symbols.Find("question"));
        }
        else if (icon != null)
        {
            slot.Icon.texture = icon;
            slot.Icon.uvRect = new Rect(0f, 0f, 1f, 1f);
        }

        var name = item == 0 ? "" : item == TradeGoods.Hint ? "Hidden place" : CartItems.NameOf(item);
        SetText(slot.Label, name.Length > 17 ? name[..16] + "." : name);
    }

    public void Draw(string padHint, string mouseHint)
    {
        Body.localScale = Vector3.one * Mathf.Min(1f, High * Screen.width / Screen.height / (_width + 30f));
        foreach (var button in _buttons)
            Tint(button.Back, button.Chosen?.Invoke() == true ? Picked : button.Area.Contains(_at) ? Over : Normal);
        foreach (var slot in _slots)
            Tint(slot.Back, slot.Item != 0 && slot.Area.Contains(_at) ? Over : Normal);
        SetActive(_cursor.gameObject, _pad);
        if (_pad)
            _cursor.rectTransform.anchoredPosition = _at;
        SetText(_hint, _message != null && Time.unscaledTime < _messageUntil ? _message : _pad ? padHint : mouseHint);
    }

    private void Tint(Image what, Color color)
    {
        if (_tints.TryGetValue(what.Pointer, out var old) && old == color)
            return;
        _tints[what.Pointer] = color;
        what.color = color;
    }

    public static void SetActive(GameObject what, bool on)
    {
        if (what.activeSelf != on)
            what.SetActive(on);
    }

    public static void SetText(Text where, string text)
    {
        if (where.text != text)
            where.text = text;
    }

    // ---- tests: they go through the same code as a player's hands ----

    /// <param name="slot">Null: the button with this name.</param>
    public string Press(string name, Slot slot, bool all)
    {
        if (!IsOpen)
            return "FAIL the window is closed";
        if ((slot?.Area ?? _buttons.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase) && b.Back.gameObject.activeSelf)?.Area) is not { } area)
            return $"FAIL no \"{name}\" in the window";
        _pretended.Enqueue(new Hands { Cursor = area.center, Press = !all, All = all });
        return "PASS pressed";
    }

    /// <summary>The place with this thing in it, by its number or its name in the game.</summary>
    public static Slot Find(IEnumerable<Slot> slots, string item) =>
        slots.FirstOrDefault(s => s.Item != 0 && (s.Item.ToString() == item || CartItems.Find(s.Item) is { } data && data._name.Replace(" ", "").Equals(item.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)));
}
