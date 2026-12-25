using Sons.Input;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// The open crates: what the player carries on the left, what is in the cart on the right. Like the big map it only asks where the
/// cursor is, so mouse and gamepad go the same way. Places are in units of a screen 1080 high, from its middle.
/// </summary>
internal static class CartScreen
{
    private const float High = 1080f;
    private const float BodyWidth = 1560f, BodyHeight = 900f;
    private const int Columns = 5, Rows = 4;
    private const float Cell = 134f, Step = 142f;
    private const float SideX = 385f, TopY = 215f;
    private const float CloseAfter = 5f;
    private const float RefreshEvery = 0.5f;
    private const float MessageTime = 4f;
    private const float LongestLetGo = 1.5f;
    private const float RepeatAfter = 0.4f, RepeatEvery = 0.09f;

    /// <summary>What the player does in one frame, no matter with what.</summary>
    private struct Hands
    {
        public Vector2 Cursor;
        public bool Press, Hold, All, Cancel;
        public int Scroll, TabStep;
    }

    private sealed class Button
    {
        public string Name;
        public Rect Area;
        public Action Click;
        public Image Back;
        public Text Text;
        public Func<bool> Chosen;
    }

    private sealed class Slot
    {
        public Rect Area;
        public GameObject Box;
        public Image Back;
        public RawImage Icon;
        public Text Count, Label;
        public int Item;
    }

    private sealed class Side
    {
        public readonly List<Slot> Slots = new();
        public List<(int Item, int Count)> Things = new();
        public Text Title, More;
        public int Row;
        public float X;
    }

    private static readonly Color Body = new(0.1f, 0.095f, 0.085f, 0.97f), Edge = new(0.25f, 0.22f, 0.18f), Normal = new(0.18f, 0.17f, 0.15f), Over = new(0.32f, 0.29f, 0.24f), Picked = new(0.7f, 0.42f, 0.15f);
    private static readonly Color Words = new(0.93f, 0.91f, 0.86f), Quiet = new(0.65f, 0.62f, 0.56f);
    private static readonly string[] Tabs = { "All", "Materials", "Food", "Weapons and ammo", "Other" };
    private static readonly Side Mine = new() { X = -SideX }, Theirs = new() { X = SideX };
    private static readonly List<Button> Buttons = new();
    private static readonly Queue<Hands> Pretended = new();

    private static GameObject _root;
    private static RectTransform _body;
    private static Text _hint;
    private static RawImage _cursor;
    private static Button _hitch;
    private static CartObject _cart;
    private static bool _open, _letGo, _pad, _dirty;
    private static int _tab;
    private static Vector2 _at, _lastMouse;
    private static float _closedAt, _nextRefresh, _nextRepeat, _messageUntil;
    private static string _message;
    private static int _openedIn;

    public static bool IsOpen => _open;

    /// <summary>Also just after closing, until the buttons are let go.</summary>
    public static bool IsBusy => _open || _letGo;

    // ---- building it, once ----

    public static void Build()
    {
        if (_root != null)
            return;
        Buttons.Clear();
        Mine.Slots.Clear();
        Theirs.Slots.Clear();
        // Off while it is built, so that nothing takes the player's controls yet.
        _root = new GameObject("Expanded crates window") { layer = 5 };
        _root.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 890;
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
        _body = MapArt.Box(_root.transform, "body", 0f, 0f, BodyWidth, BodyHeight);
        MapArt.Panel(_body, "edge", Edge, 0f, 0f, BodyWidth + 8f, BodyHeight + 8f, 24f);
        MapArt.Panel(_body, "back", Body, 0f, 0f, BodyWidth, BodyHeight, 22f);
        MapArt.Picture(_body, "line", MapArt.Plain, Edge, 0f, -10f, 3f, 660f);
        for (var i = 0; i < Tabs.Length; i++)
        {
            var tab = i;
            Label($"tab {Tabs[i]}", Tabs[i], (i - 2) * 250f, 395f, 240f, () => Choose(tab), () => _tab == tab);
        }

        BuildSide(Mine);
        BuildSide(Theirs);
        Label("store all", "Store all", -SideX, -375f, 260f, StoreAll);
        Label("take all", "Take all", SideX, -375f, 260f, TakeAll);
        _hitch = Label("hitch", "Hitch", -65f, -375f, 230f, Hitch);
        Label("close", "Close", 130f, -375f, 140f, Close);
        _hint = MapArt.Words(_body, "hint", "", 21, Quiet, 0f, -427f, BodyWidth, 34f, TextAnchor.MiddleCenter);
        _cursor = MapArt.Symbol(_body, "cursor", Symbols.Find("cursor"), Color.white, 0f, 0f, 44f);
        _cursor.rectTransform.pivot = new Vector2(0.15f, 0.93f);
    }

    private static void BuildSide(Side side)
    {
        side.Title = MapArt.Words(_body, "title", "", 28, Words, side.X, 325f, Columns * Step, 40f, TextAnchor.MiddleLeft);
        side.More = MapArt.Words(_body, "more", "", 20, Quiet, side.X, 325f, Columns * Step, 40f, TextAnchor.MiddleRight);
        for (var i = 0; i < Columns * Rows; i++)
        {
            var (x, y) = (side.X + (i % Columns - (Columns - 1) / 2f) * Step, TopY - i / Columns * Step);
            var back = MapArt.Panel(_body, "slot", Normal, x, y, Cell, Cell, 12f);
            var icon = MapArt.Picture(back.transform, "icon", MapArt.Plain, Color.white, 0f, 14f, 84f, 84f);
            side.Slots.Add(new Slot
            {
                Area = new Rect(x - Cell / 2f, y - Cell / 2f, Cell, Cell),
                Box = back.gameObject,
                Back = back,
                Icon = icon,
                Count = MapArt.Words(back.transform, "count", "", 24, Words, 0f, 46f, Cell - 16f, 30f, TextAnchor.MiddleRight, true),
                Label = MapArt.Words(back.transform, "label", "", 16, Quiet, 0f, -50f, Cell - 8f, 26f, TextAnchor.MiddleCenter),
            });
        }
    }

    private static Button Label(string name, string text, float x, float y, float width, Action click, Func<bool> chosen = null)
    {
        const float high = 54f;
        var back = MapArt.Panel(_body, name, Normal, x, y, width, high, 12f);
        var button = new Button { Name = name, Area = new Rect(x - width / 2f, y - high / 2f, width, high), Click = click, Back = back, Chosen = chosen, Text = MapArt.Words(back.transform, "text", text, 24, Words, 0f, 0f, width, high, TextAnchor.MiddleCenter) };
        Buttons.Add(button);
        return button;
    }

    // ---- opening and closing ----

    /// <returns>For the tests: begins with PASS or FAIL.</returns>
    public static string Open(CartObject cart)
    {
        if (_root == null)
            return "FAIL the window is not built yet";
        if (!Carts.All.ContainsKey(cart.Id))
            return "FAIL this cart is not in the book";
        (_cart, _open, _letGo, _message) = (cart, true, false, null);
        (_tab, Mine.Row, Theirs.Row) = (0, 0, 0);
        _pad = Sons.Input.InputSystem.IsGamePad;
        _at = Theirs.Slots[0].Area.center;
        _lastMouse = UnityEngine.Input.mousePosition;
        Pretended.Clear();
        _openedIn = Time.frameCount;
        Fill();
        _root.SetActive(true);
        Draw();
        return "PASS open";
    }

    public static void Close()
    {
        if (!_open)
            return;
        (_open, _letGo, _cart) = (false, true, null);
        _closedAt = Time.unscaledTime;
        _body.gameObject.SetActive(false);
    }

    public static void CloseNow()
    {
        Close();
        _letGo = false;
        if (_root == null)
            return;
        _root.SetActive(false);
        _body.gameObject.SetActive(true);
    }

    public static void Refresh() => _dirty = true;

    public static void Say(string message) => (_message, _messageUntil) = (message, Time.unscaledTime + MessageTime);

    public static void Update()
    {
        if (!_open)
        {
            var (keys, pad) = (Keyboard.current, Gamepad.current);
            // Otherwise the press that closed it would open the game's menu, or make the player crouch.
            var held = (keys != null && (keys.escapeKey.isPressed || keys.eKey.isPressed)) || (pad != null && (pad.buttonEast.isPressed || pad.buttonSouth.isPressed)) || UnityEngine.Input.GetMouseButton(0);
            if (!held || Time.unscaledTime - _closedAt > LongestLetGo)
                CloseNow();
            return;
        }

        // The press that opened it would also close it, or take something.
        if (Time.frameCount == _openedIn)
            return;
        if (_cart is not { Alive: true } || !Carts.All.ContainsKey(_cart.Id) || !Settings.CartsOn || Vector3.Distance(_cart.PromptAt, LocalPlayer.Transform.position) > CloseAfter)
        {
            Close();
            return;
        }

        Hands hands;
        if (Pretended.Count > 0)
        {
            hands = Pretended.Dequeue();
            _at = hands.Cursor;
        }
        else
        {
            hands = ReadHands();
        }

        Work(hands);
        if (!_open)
            return;
        if (_dirty || Time.unscaledTime >= _nextRefresh)
            Fill();
        Draw();
    }

    // ---- the hands ----

    private static Hands ReadHands()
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
            _at = (mouse - new Vector2(Screen.width, Screen.height) / 2f) * (High / Screen.height) / _body.localScale.x;
            hands.Press |= UnityEngine.Input.GetMouseButtonDown(0);
            hands.Hold |= UnityEngine.Input.GetMouseButton(0);
            hands.All |= UnityEngine.Input.GetMouseButtonDown(1);
            hands.Scroll += Math.Sign(UnityEngine.Input.mouseScrollDelta.y);
        }

        if (keys != null)
            hands.Cancel |= keys.escapeKey.wasPressedThisFrame || keys.eKey.wasPressedThisFrame;
        _at = new Vector2(Mathf.Clamp(_at.x, -BodyWidth / 2f, BodyWidth / 2f), Mathf.Clamp(_at.y, -BodyHeight / 2f, BodyHeight / 2f));
        hands.Cursor = _at;
        return hands;
    }

    private static int One(UnityEngine.InputSystem.Controls.ButtonControl button) => button.wasPressedThisFrame ? 1 : 0;

    /// <summary>The D-pad goes from one thing to the next.</summary>
    private static Vector2 Nearest(Vector2 to) =>
        Mine.Slots.Concat(Theirs.Slots).Select(s => s.Area.center).Concat(Buttons.Select(b => b.Area.center)).OrderBy(p => (p - to).sqrMagnitude).First();

    // ---- working ----

    private static void Work(Hands hands)
    {
        if (hands.Cancel)
        {
            Close();
            return;
        }

        if (hands.TabStep != 0)
            Choose((_tab + hands.TabStep + Tabs.Length) % Tabs.Length);
        var side = hands.Cursor.x < 0f ? Mine : Theirs;
        if (hands.Scroll != 0)
        {
            side.Row = Mathf.Clamp(side.Row - hands.Scroll, 0, LastRow(side));
            _dirty = true;
        }

        var slot = side.Slots.FirstOrDefault(s => s.Item != 0 && s.Area.Contains(hands.Cursor));
        var now = Time.unscaledTime;
        if (hands.Press)
        {
            _nextRepeat = now + RepeatAfter;
            if (slot != null)
                Move(side, slot.Item, 1);
            else
                Buttons.FirstOrDefault(b => b.Back.gameObject.activeSelf && b.Area.Contains(hands.Cursor))?.Click();
        }
        else if (hands.Hold && slot != null && now >= _nextRepeat)
        {
            _nextRepeat = now + RepeatEvery;
            Move(side, slot.Item, 1);
        }

        if (hands.All && slot != null)
            Move(side, slot.Item, int.MaxValue);
    }

    private static int LastRow(Side side) => Math.Max(0, (side.Things.Count + Columns - 1) / Columns - Rows);

    private static void Choose(int tab)
    {
        (_tab, Mine.Row, Theirs.Row, _dirty) = (tab, 0, 0, true);
    }

    private static void Move(Side side, int item, int count)
    {
        if (side == Mine)
            Carts.Put(_cart.Id, item, count);
        else
            Carts.Take(_cart.Id, item, count);
        _dirty = true;
    }

    private static void StoreAll()
    {
        if (Carts.All[_cart.Id].Kind == CartKind.Pile)
        {
            Say("Things can only be taken out of this.");
            return;
        }

        var kept = 0;
        foreach (var (item, count) in Mine.Things.ToList())
        {
            // Nobody wants to stand there without an axe.
            if (_tab == 0 && CartItems.IsTool(item))
                kept++;
            else
                Carts.Put(_cart.Id, item, count);
        }

        if (kept > 0)
            Say("Weapons and tools stay with you.");
        _dirty = true;
    }

    private static void TakeAll()
    {
        foreach (var (item, count) in Theirs.Things.ToList())
        {
            if (CartItems.Room(item) > 0)
                Carts.Take(_cart.Id, item, count);
        }

        _dirty = true;
    }

    private static void Hitch()
    {
        var cart = Carts.All[_cart.Id];
        var problem = cart.PulledBy != 0 ? Carts.Ask(CartTalk.Free(cart.Id))
            : Carts.PullerFor(cart.Id) is var puller and not 0 ? Carts.Ask(CartTalk.Hitch(cart.Id, puller)) : "Bring it close to a golf cart or another cargo cart first.";
        if (problem != null)
            Say(problem);
        _dirty = true;
    }

    // ---- drawing ----

    private static void Fill()
    {
        _dirty = false;
        _nextRefresh = Time.unscaledTime + RefreshEvery;
        var cart = Carts.All[_cart.Id];
        Mine.Things = InTab(CartItems.Bag());
        Theirs.Things = InTab(CartItems.Sorted(cart.Things.Keys.Select(Cart.ItemOf).Distinct().Select(i => (i, cart.CountOf(i)))));
        SetText(Mine.Title, "You carry");
        SetText(Theirs.Title, cart.Kind switch { CartKind.Golf => "Golf cart", CartKind.Cargo => "Cargo cart", _ => "What was in the cart" });
        Fill(Mine, null);
        Fill(Theirs, cart);
        SetActive(_hitch.Back.gameObject, cart.Kind == CartKind.Cargo);
        SetText(_hitch.Text, cart.PulledBy != 0 ? "Unhitch" : "Hitch");
    }

    private static List<(int Item, int Count)> InTab(List<(int Item, int Count)> things) => _tab == 0 ? things : things.Where(t => (int)CartItems.GroupOf(t.Item) == _tab).ToList();

    private static void Fill(Side side, Cart cart)
    {
        side.Row = Math.Min(side.Row, LastRow(side));
        for (var i = 0; i < side.Slots.Count; i++)
        {
            var slot = side.Slots[i];
            var at = side.Row * Columns + i;
            if (at >= side.Things.Count)
            {
                slot.Item = 0;
                SetActive(slot.Icon.gameObject, false);
                SetText(slot.Count, "");
                SetText(slot.Label, "");
                continue;
            }

            var (item, count) = side.Things[at];
            if (slot.Item != item)
            {
                slot.Item = item;
                var icon = CartItems.IconOf(item);
                slot.Icon.texture = icon;
                slot.Icon.uvRect = new Rect(0f, 0f, 1f, 1f);
                SetActive(slot.Icon.gameObject, icon != null);
                var name = CartItems.NameOf(item);
                SetText(slot.Label, name.Length > 17 ? name[..16] + "." : name);
            }

            SetText(slot.Count, cart == null || cart.Kind == CartKind.Pile ? $"{count}" : $"{count}/{CartItems.MostOf(cart.Kind, item)}");
        }

        SetText(side.More, side.Things.Count == 0 ? "nothing here" : LastRow(side) > 0 ? $"{side.Row + 1} of {LastRow(side) + 1}, scroll for more" : "");
    }

    private static void Draw()
    {
        _body.localScale = Vector3.one * Mathf.Min(1f, High * Screen.width / Screen.height / (BodyWidth + 30f));
        foreach (var button in Buttons)
            Tint(button.Back, button.Chosen?.Invoke() == true ? Picked : button.Area.Contains(_at) ? Over : Normal);
        foreach (var slot in Mine.Slots)
            Tint(slot.Back, slot.Item != 0 && slot.Area.Contains(_at) ? Over : Normal);
        foreach (var slot in Theirs.Slots)
            Tint(slot.Back, slot.Item != 0 && slot.Area.Contains(_at) ? Over : Normal);
        SetActive(_cursor.gameObject, _pad);
        if (_pad)
            _cursor.rectTransform.anchoredPosition = _at;
        SetText(_hint, _message != null && Time.unscaledTime < _messageUntil ? _message
            : _pad ? "A: one, hold for more   X: all of it   LB RB: kind   LT RT: scroll   B: close"
            : "Click: one, hold for more   Right click: all of it   Wheel: scroll   E or Esc: close");
    }

    private static readonly Dictionary<IntPtr, Color> Tints = new();

    private static void Tint(Image what, Color color)
    {
        if (Tints.TryGetValue(what.Pointer, out var old) && old == color)
            return;
        Tints[what.Pointer] = color;
        what.color = color;
    }

    private static void SetActive(GameObject what, bool on)
    {
        if (what.activeSelf != on)
            what.SetActive(on);
    }

    private static void SetText(Text where, string text)
    {
        if (where.text != text)
            where.text = text;
    }

    // ---- tests: they go through the same code as a player's hands ----

    public static string Describe() => $"{(_open ? "open" : "closed")}, left {Mine.Things.Count}, right {Theirs.Things.Count}, says \"{(_open ? _hint.text : "")}\"";

    /// <summary>Puts the cursor onto something and presses. "mine ITEM", "theirs ITEM", or the name of a button.</summary>
    public static string Press(string what, bool all)
    {
        if (!_open)
            return "FAIL the window is closed";
        Vector2? at = null;
        if (what.Split(' ', 2) is [("mine" or "theirs") and var side, var item])
            at = (side == "mine" ? Mine : Theirs).Slots.FirstOrDefault(s => s.Item != 0 && (s.Item.ToString() == item || CartItems.Find(s.Item)._name.Replace(" ", "").Equals(item.Replace(" ", ""), StringComparison.OrdinalIgnoreCase)))?.Area.center;
        else
            at = Buttons.FirstOrDefault(b => b.Name.Equals(what, StringComparison.OrdinalIgnoreCase) && b.Back.gameObject.activeSelf)?.Area.center;
        if (at is not { } place)
            return $"FAIL no \"{what}\" in the window";
        Pretended.Enqueue(new Hands { Cursor = place, Press = !all, All = all });
        return "PASS pressed";
    }
}
