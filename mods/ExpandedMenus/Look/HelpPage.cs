using HarmonyLib;
using Sons.Gui;
using Sons.Input;
using SonsSdk;
using TheForest.Utils;
using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.InputSystem.Controls;
using UnityEngine.UI;
using InputSystem = Sons.Input.InputSystem;
using Object = UnityEngine.Object;

namespace ExpandedMenus;

/// <summary>
/// The help page: what the mod can do, in groups, each feature with its key and its button on a gamepad. Expanded Core says what stands on it, so only
/// what is switched on and the keys that are really set. It opens from the pause bar, the main menu and with a key; mouse, keyboard and gamepad all work.
/// While it is open the player's controls rest, and Escape and B belong to it and not to the pause menu below.
/// </summary>
public static class HelpPage
{
    private const float High = 1080f, Left = 150f, ListWide = 400f, ListTop = 190f, RowHigh = 56f;
    private const float TextLeft = 640f, TextWide = 1080f, Top = 150f, Bottom = 96f;
    private const float PlateHigh = 32f, WheelStep = 130f, StickSpeed = 1500f, LongestLetGo = 1.5f;
    private static readonly Color Red = new(0.9f, 0.14f, 0.1f);

    private sealed class Row
    {
        public RectTransform Rt;
        public TextMeshProUGUI T;
        public Image Back, Mark;
        public float Hover = -1f;
    }

    private static readonly List<Row> Rows = new();
    private static readonly Scrolling Scroll = new();
    private static HelpView _view = new();
    private static GameObject _root;
    private static RectTransform _list, _frame, _content, _bar, _back;
    private static CanvasGroup _group;
    private static TextMeshProUGUI _hint, _backText;
    private static TMP_FontAsset _bold, _regular;
    private static int _at, _openedIn, _layoutIn;
    private static bool _open, _letGo, _pad, _overPause, _sent;
    private static float _closedAt, _high, _repeatAt;
    private static Vector2 _mouse;

    /// <summary>Expanded Core is there and says what stands on the page.</summary>
    public static bool Available => AppDomain.CurrentDomain.GetData("ExpandedCore.help") is Func<List<string[]>>;

    /// <summary>Also just after closing, until the buttons are let go.</summary>
    public static bool IsBusy => _open || _letGo;

    // Escape and B go to the pause menu through this one: not while the page lies over it.
    [HarmonyPatch(typeof(PauseMenu), nameof(PauseMenu.OnBack))]
    private static class PauseMenuBack
    {
        private static bool Prefix() => !IsBusy;
    }

    // ---- opening and closing ----

    /// <returns>Why not, or null.</returns>
    public static string Open()
    {
        if (_open)
            return null;
        if (AppDomain.CurrentDomain.GetData("ExpandedCore.help") is not Func<List<string[]>> rows)
            return "Expanded Core is not there";
        _overPause = PauseMenu.IsActive;
        if (Core.InGame && !_overPause && !LocalPlayer.IsInWorld)
            return "not now";
        // Our own windows rest the controls with the state "Console" too, so this also keeps the page away from them.
        if (InputSystem.GetState(InputState.Console) || InputSystem.GetState(InputState.Chat) || InputSystem.GetState(InputState.TextInput))
            return "not now";
        _view = HelpView.Read(rows());
        if (_view.Groups.Count == 0)
            return "nothing to show";
        Build();
        _at = Math.Min(_at, _view.Groups.Count - 1);
        FillList();
        (_open, _letGo) = (true, false);
        _openedIn = Time.frameCount;
        _mouse = UnityEngine.Input.mousePosition;
        _group.alpha = 0f;
        _root.SetActive(true);
        // The menu below must not follow the stick or A.
        if (EventSystem.current is { } events && events)
        {
            _sent = events.sendNavigationEvents;
            events.sendNavigationEvents = false;
        }

        Device(true);
        Choose(_at);
        Title.Changed();
        return null;
    }

    public static void Close()
    {
        if (!_open)
            return;
        (_open, _letGo) = (false, true);
        _closedAt = Time.unscaledTime;
        _group.alpha = 0f;
    }

    public static void CloseNow()
    {
        Close();
        Finish();
    }

    // The buttons are let go: the controls go back to whatever is below.
    private static void Finish()
    {
        if (!_letGo)
            return;
        _letGo = false;
        if (_root)
            _root.SetActive(false);
        if (EventSystem.current is { } events && events)
            events.sendNavigationEvents = _sent;
        Title.Changed();
    }

    // ---- every frame ----

    public static void Tick()
    {
        if (!IsBusy)
            return;
        if (!_root)
        {
            // Something took the page away: nobody may be left without controls.
            _letGo = true;
            _open = false;
            Finish();
            return;
        }

        if (!_open)
        {
            if (!Held() || Time.unscaledTime - _closedAt > LongestLetGo)
                Finish();
            return;
        }

        // The pause menu went away below it, for instance because the player died.
        if (_overPause && !PauseMenu.IsActive)
        {
            Close();
            return;
        }

        var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        _group.alpha = Mathf.MoveTowards(_group.alpha, 1f, dt * 8f);
        // A text only knows how high it is after it has been on the screen once.
        if (_layoutIn != 0 && Time.frameCount > _layoutIn)
        {
            _layoutIn = 0;
            Lay();
        }

        Device(false);
        if (Application.isFocused && Time.frameCount > _openedIn)
            Hands(dt);
        if (!_open)
            return;
        Paint(dt);
        if (Scroll.Move(dt))
            Place();
    }

    private static bool Held()
    {
        var (keys, pad) = (Keyboard.current, Gamepad.current);
        return keys != null && keys.escapeKey.isPressed || pad != null && (pad.buttonEast.isPressed || pad.buttonSouth.isPressed) || UnityEngine.Input.GetMouseButton(0);
    }

    private static void Hands(float dt)
    {
        var step = 0;
        if (Keyboard.current is { } keys)
        {
            if (keys.escapeKey.wasPressedThisFrame)
            {
                Close();
                return;
            }

            step += One(keys.eKey) + One(keys.downArrowKey) - One(keys.qKey) - One(keys.upArrowKey);
            Scroll.By(((keys.pageDownKey.isPressed || keys.sKey.isPressed ? 1f : 0f) - (keys.pageUpKey.isPressed || keys.wKey.isPressed ? 1f : 0f)) * StickSpeed * dt);
        }

        if (Gamepad.current is { } pad)
        {
            if (pad.buttonEast.wasPressedThisFrame)
            {
                Close();
                return;
            }

            step += One(pad.rightShoulder) - One(pad.leftShoulder);
            var way = (pad.dpad.down.isPressed ? 1 : 0) - (pad.dpad.up.isPressed ? 1 : 0);
            if (way == 0)
                _repeatAt = 0f;
            else if (Time.unscaledTime >= _repeatAt)
            {
                step += way;
                _repeatAt = Time.unscaledTime + (_repeatAt == 0f ? 0.4f : 0.14f);
            }

            var (left, right) = (pad.leftStick.y.ReadValue(), pad.rightStick.y.ReadValue());
            var stick = Mathf.Abs(right) > Mathf.Abs(left) ? right : left;
            if (Mathf.Abs(stick) > 0.2f)
                Scroll.By(-stick * Mathf.Abs(stick) * StickSpeed * dt);
        }

        var wheel = UnityEngine.Input.mouseScrollDelta.y;
        if (wheel != 0f)
            Scroll.By(-Mathf.Clamp(wheel, -3f, 3f) * WheelStep);
        if (UnityEngine.Input.GetMouseButtonDown(0))
        {
            _mouse = UnityEngine.Input.mousePosition;
            if (Over(_back))
            {
                Close();
                return;
            }

            var hit = Rows.FindIndex(r => Over(r.Rt));
            if (hit >= 0)
                Choose(hit);
        }

        if (step != 0)
            Choose(_view.Step(_at, step));
    }

    private static int One(ButtonControl button) => button.wasPressedThisFrame ? 1 : 0;

    private static bool Over(RectTransform what) => Application.isFocused && RectTransformUtility.RectangleContainsScreenPoint(what, _mouse, null);

    /// <summary>The hints name the buttons of what the player uses.</summary>
    private static void Device(bool always)
    {
        _mouse = UnityEngine.Input.mousePosition;
        var pad = InputSystem.IsGamePad;
        if (pad == _pad && !always)
            return;
        _pad = pad;
        _hint.text = pad ? "LB  RB   group        Stick   scroll" : "Q  E   group        Wheel   scroll";
        _backText.text = $"BACK   <color=#ffffff99><size=15>{(pad ? "B" : "ESC")}</size></color>";
    }

    private static void Choose(int group)
    {
        _at = group;
        Scroll.ToTop();
        FillText();
        _layoutIn = Time.frameCount;
    }

    private static void Paint(float dt)
    {
        for (var i = 0; i < Rows.Count; i++)
        {
            var r = Rows[i];
            var goal = i == _at ? 1f : !_pad && Over(r.Rt) ? 0.5f : 0f;
            if (r.Hover == goal)
                continue;
            r.Hover = r.Hover < 0f || Mathf.Abs(goal - r.Hover) < 0.01f ? goal : Mathf.Lerp(r.Hover, goal, 1f - Mathf.Exp(-dt * 14f));
            r.T.color = new Color(1f, 1f, 1f, 0.55f + 0.45f * r.Hover);
            r.Back.color = new Color(1f, 1f, 1f, 0.07f * r.Hover);
            r.Mark.color = new Color(Red.r, Red.g, Red.b, i == _at ? r.Hover : 0f);
        }

        _backText.color = new Color(1f, 1f, 1f, !_pad && Over(_back) ? 1f : 0.7f);
    }

    // ---- building ----

    private static TMP_FontAsset Font(string name)
    {
        if (GameResources.GetFont(name) is { } f && f)
            return f;
        foreach (var a in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (a.name == name)
                return a;
        return null;
    }

    private static void Build()
    {
        // Fonts of the main menu may be gone in a world, so they are looked for each time.
        var bold = Font("RobotoCondensed-Bold SDF") ?? TMP_Settings.defaultFontAsset;
        var regular = Font("Montserrat-Regular SDF") ?? Font("Montserrat-Medium SDF") ?? TMP_Settings.defaultFontAsset;
        if (_root && _bold == bold && _regular == regular)
            return;
        if (_root)
            Object.Destroy(_root);
        (_bold, _regular) = (bold, regular);
        Rows.Clear();
        // Off while it is built, so that nothing takes the player's controls yet.
        _root = new GameObject("ExpandedHelp") { layer = 5 };
        _root.SetActive(false);
        Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, High);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        // By the height; on a screen narrower than 16:9 by the width, or the text would run out of it.
        scaler.matchWidthOrHeight = Screen.width * 9 < Screen.height * 16 ? 0f : 1f;
        // Clicks end here and do not press the menu below.
        _root.AddComponent<GraphicRaycaster>();
        _group = _root.AddComponent<CanvasGroup>();
        var mouse = _root.AddComponent<InputCursorState>();
        mouse._enabled = true;
        mouse._hardwareCursor = true;
        mouse._priority = 100;
        _root.AddComponent<InputActionMapState>()._applyState = InputState.Console;

        var ground = Img("Ground", _root.transform, new Color(0.03f, 0.02f, 0.02f, 0.97f));
        ground.raycastTarget = true;
        Stretch(ground.rectTransform);

        var head = Text("Heading", _root.transform, _bold, 44f, 1f);
        head.text = "HELP";
        At(head.rectTransform, Left, 44f, 800f, 56f);
        var sub = Text("Sub", _root.transform, _regular, 18f, 0.3f);
        sub.text = "What this mod adds. Only what is switched on in this game, with the buttons that are set.";
        sub.color = new Color(1f, 1f, 1f, 0.55f);
        At(sub.rectTransform, Left, 102f, 1400f, 28f);

        _list = Box("Groups", _root.transform);
        At(_list, Left, ListTop, ListWide, 800f);
        _frame = Box("Frame", _root.transform);
        _frame.anchorMin = new Vector2(0f, 0f);
        _frame.anchorMax = new Vector2(0f, 1f);
        _frame.pivot = new Vector2(0f, 1f);
        _frame.offsetMin = new Vector2(TextLeft, Bottom);
        _frame.offsetMax = new Vector2(TextLeft + TextWide + 40f, -Top);
        _frame.gameObject.AddComponent<RectMask2D>();
        var bar = Img("Bar", _root.transform, new Color(1f, 1f, 1f, 0.2f));
        bar.sprite = Gfx.Rounded(2);
        bar.type = Image.Type.Sliced;
        _bar = bar.rectTransform;
        At(_bar, TextLeft + TextWide + 60f, Top, 5f, 100f);

        _hint = Text("Hint", _root.transform, _regular, 17f, 0.4f);
        _hint.color = new Color(1f, 1f, 1f, 0.5f);
        FromBottom(_hint.rectTransform, Left, 700f);
        _backText = Text("Back", _root.transform, _regular, 17f, 0.4f);
        _backText.alignment = TextAlignmentOptions.MidlineRight;
        _back = _backText.rectTransform;
        FromBottom(_back, TextLeft + TextWide - 160f, 160f);
    }

    private static void FillList()
    {
        foreach (var r in Rows)
            Away(r.Rt);
        Rows.Clear();
        for (var i = 0; i < _view.Groups.Count; i++)
        {
            var back = Img("Group", _list, Color.clear);
            back.sprite = Gfx.Rounded(6);
            back.type = Image.Type.Sliced;
            At(back.rectTransform, 0f, i * RowHigh, ListWide, RowHigh - 6f);
            var mark = Img("Mark", back.transform, Color.clear);
            At(mark.rectTransform, 0f, 10f, 3f, RowHigh - 26f);
            var t = Text("Name", back.transform, _bold, 24f, 1f);
            t.fontStyle = FontStyles.UpperCase;
            t.text = _view.Groups[i].Name;
            At(t.rectTransform, 22f, 0f, ListWide - 30f, RowHigh - 6f);
            Rows.Add(new Row { Rt = back.rectTransform, T = t, Back = back, Mark = mark });
        }
    }

    private sealed class Piece
    {
        public RectTransform Rt;
        public TextMeshProUGUI Title, Text;
        public readonly List<Line> Lines = new();
    }

    private sealed class Line
    {
        public RectTransform Key, Pad;
        public TextMeshProUGUI KeyText, PadText, What;
        public bool Table;
    }

    private static readonly List<Piece> Pieces = new();
    private static TextMeshProUGUI _keyHead, _padHead;

    private static void FillText()
    {
        if (_content)
            Away(_content);
        Pieces.Clear();
        _content = Box("Content", _frame);
        At(_content, 0f, 0f, TextWide, 100f);
        _keyHead = _padHead = null;
        foreach (var entry in _view.Groups[_at].Entries)
        {
            var piece = new Piece { Rt = Box("Entry", _content) };
            var table = entry.Title == null;
            if (table)
            {
                _keyHead = Small("KEYBOARD", piece.Rt);
                _padHead = Small("XBOX PAD", piece.Rt);
            }
            else
            {
                piece.Title = Text("Title", piece.Rt, _bold, 26f, 0.5f);
                piece.Title.text = entry.Title;
                piece.Text = Text("Text", piece.Rt, _regular, 20f, 0.2f);
                piece.Text.alignment = TextAlignmentOptions.TopLeft;
                piece.Text.enableWordWrapping = true;
                piece.Text.lineSpacing = 8f;
                piece.Text.color = new Color(1f, 1f, 1f, 0.75f);
                piece.Text.text = entry.Text;
            }

            foreach (var button in entry.Buttons)
            {
                var line = new Line { Table = table };
                (line.Key, line.KeyText) = Plate(piece.Rt, button.Key, 4);
                (line.Pad, line.PadText) = Plate(piece.Rt, button.Pad, 15);
                line.What = Text("What", piece.Rt, _regular, table ? 20f : 18f, 0.2f);
                line.What.text = button.What;
                line.What.color = new Color(1f, 1f, 1f, table ? 0.85f : 0.55f);
                piece.Lines.Add(line);
            }

            Pieces.Add(piece);
        }

        Lay();
    }

    private static TextMeshProUGUI Small(string text, Transform parent)
    {
        var t = Text("Head", parent, _bold, 16f, 1.5f);
        t.text = text;
        t.color = new Color(1f, 1f, 1f, 0.45f);
        return t;
    }

    /// <summary>A key on a square plate, a button of the gamepad on a round one. Without a text there is nothing to be seen.</summary>
    private static (RectTransform, TextMeshProUGUI) Plate(Transform parent, string text, int round)
    {
        var plate = Img("Plate", parent, new Color(1f, 1f, 1f, text == "" ? 0f : 0.1f));
        plate.sprite = Gfx.Rounded(round);
        plate.type = Image.Type.Sliced;
        var t = Text("Button", plate.transform, _bold, 18f, 0.5f);
        t.alignment = TextAlignmentOptions.Center;
        t.text = text;
        Stretch(t.rectTransform);
        return (plate.rectTransform, t);
    }

    // Everything below each other, by how high the texts are.
    private static void Lay()
    {
        const float whatWide = 470f, keyWide = 200f;
        var y = 0f;
        foreach (var piece in Pieces)
        {
            var inner = 0f;
            if (piece.Title)
            {
                At(piece.Title.rectTransform, 0f, inner, TextWide, 36f);
                inner += 40f;
                var tall = Mathf.Ceil(piece.Text.GetPreferredValues(piece.Text.text, TextWide, 0f).y);
                At(piece.Text.rectTransform, 0f, inner, TextWide, tall);
                inner += tall + 10f;
            }
            else
            {
                At(_keyHead.rectTransform, whatWide, inner, keyWide, 30f);
                At(_padHead.rectTransform, whatWide + keyWide, inner, 300f, 30f);
                inner += 38f;
            }

            foreach (var line in piece.Lines)
            {
                var (key, pad) = (Wide(line.KeyText), Wide(line.PadText));
                if (line.Table)
                {
                    At(line.What.rectTransform, 0f, inner, whatWide - 16f, PlateHigh);
                    At(line.Key, whatWide, inner, key, PlateHigh);
                    At(line.Pad, whatWide + keyWide, inner, pad, PlateHigh);
                    inner += PlateHigh + 12f;
                    continue;
                }

                var x = 0f;
                foreach (var (plate, wide) in new[] { (line.Key, key), (line.Pad, pad) })
                {
                    At(plate, x, inner, wide, PlateHigh);
                    if (wide > 0f)
                        x += wide + 8f;
                }

                At(line.What.rectTransform, x + 8f, inner, TextWide - x - 8f, PlateHigh);
                inner += PlateHigh + 8f;
            }

            At(piece.Rt, 0f, y, TextWide, inner);
            y += inner + 26f;
        }

        _high = y;
        _content.sizeDelta = new Vector2(TextWide, y);
        Scroll.Fit(_high, _frame.rect.height);
        Place();
    }

    private static float Wide(TextMeshProUGUI t) => t.text == "" ? 0f : Mathf.Max(PlateHigh + 6f, Mathf.Ceil(t.GetPreferredValues(t.text).x) + 24f);

    private static void Place()
    {
        _content.anchoredPosition = new Vector2(0f, Scroll.At);
        var view = _frame.rect.height;
        var needed = Scroll.Most > 0f && view > 0f;
        if (_bar.gameObject.activeSelf != needed)
            _bar.gameObject.SetActive(needed);
        if (!needed)
            return;
        var tall = Mathf.Max(40f, view * view / _high);
        _bar.sizeDelta = new Vector2(5f, tall);
        _bar.anchoredPosition = new Vector2(TextLeft + TextWide + 60f, -Top - (view - tall) * Scroll.At / Scroll.Most);
    }

    /// <summary>At once: destroyed things are drawn once more.</summary>
    private static void Away(RectTransform what)
    {
        what.gameObject.SetActive(false);
        Object.Destroy(what.gameObject);
    }

    private static RectTransform Box(string name, Transform parent)
    {
        var r = new GameObject(name).AddComponent<RectTransform>();
        r.SetParent(parent, false);
        return r;
    }

    private static Image Img(string name, Transform parent, Color c)
    {
        var i = new GameObject(name).AddComponent<Image>();
        i.transform.SetParent(parent, false);
        i.color = c;
        i.raycastTarget = false;
        return i;
    }

    private static TextMeshProUGUI Text(string name, Transform parent, TMP_FontAsset font, float size, float spacing)
    {
        var t = Gfx.Text(name, parent, size, TextAlignmentOptions.MidlineLeft);
        t.font = font;
        t.characterSpacing = spacing;
        return t;
    }

    private static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    /// <summary>From the top left of its parent.</summary>
    private static void At(RectTransform r, float x, float y, float wide, float tall)
    {
        r.anchorMin = r.anchorMax = r.pivot = new Vector2(0f, 1f);
        r.anchoredPosition = new Vector2(x, -y);
        r.sizeDelta = new Vector2(wide, tall);
    }

    private static void FromBottom(RectTransform r, float x, float wide)
    {
        r.anchorMin = r.anchorMax = r.pivot = Vector2.zero;
        r.anchoredPosition = new Vector2(x, 36f);
        r.sizeDelta = new Vector2(wide, 36f);
    }

    // ---- the key, and tests ----

    /// <summary>"key" is the player's key, called by Expanded Core; the others are for the test console.</summary>
    public static string Command(string text)
    {
        var words = (text ?? "").Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var number = words.Length > 1 && int.TryParse(words[1], out var n) ? n : (int?)null;
        try
        {
            switch (words.FirstOrDefault())
            {
                case "key" when _open:
                case "close":
                    Close();
                    return "PASS closed";
                case "key":
                case "open":
                    return Open() is { } problem ? $"FAIL {problem}" : "PASS open";
                case "group" when _open && number is { } group && group >= 1 && group <= _view.Groups.Count:
                    Choose(group - 1);
                    return $"PASS {_view.Groups[_at].Name}";
                case "scroll" when _open && number is { } distance:
                    Scroll.By(distance);
                    return $"PASS to {Scroll.Goal:0} of {Scroll.Most:0}";
                case "shown":
                    var fine = _open && _group.alpha > 0.99f && Pieces.Count > 0 && _high > 0f;
                    return $"{(fine ? "PASS" : "FAIL")} {(_open ? "open" : "closed")}, {_view.Groups.Count} groups, now {(_open ? _view.Groups[_at].Name : "none")} with {Pieces.Count} entries, {_high:0} high, scrolled {Scroll.At:0} of {Scroll.Most:0}";
                case "gone":
                    return IsBusy ? "FAIL it is still there" : "PASS closed, the controls are free";
                default:
                    return "FAIL help open, close, shown, gone, group 1, scroll 300, has X, hasnot X";
            }
        }
        catch (Exception e)
        {
            Core.Err(e);
            return $"FAIL {e.Message}";
        }
    }
}
