using UnityEngine;
using SonsSdk;
using Sons.Gui;
using TMPro;
using UnityEngine.EventSystems;
using UnityEngine.Events;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace ExpandedMenus;

// The pause menu as a bar across the top, like the title screen's menus: the day and the time on the left, the menu's
// pages as tabs in the middle (Q / E or the shoulder buttons step through them), Quit on the right and how to resume
// at the bottom. The game's own buttons stay where they were, hidden: the tabs press them, so everything they do (and
// the gamepad's way through them) is the game's own.
public static class PauseBar
{
    public const float Height = 76;
    static readonly Color Red = new(0.9f, 0.14f, 0.1f);

    sealed class Tab
    {
        public RectTransform Rt;
        public TextMeshProUGUI T;
        public GameObject Src;
        // A page of ours instead of a button of the game.
        public Action Go;
        public float Hover;
        public bool Over, Right;
    }

    static IntPtr _menu;
    static RectTransform _bar, _mark;
    static TextMeshProUGUI _clock, _prevKey, _nextKey, _resume;
    static GameObject _strip;
    static CanvasGroup _buttons;
    static readonly List<Tab> Tabs = new();
    static Tab _quit, _back;
    static float _markX, _markW;
    // Just opened: a text can't tell how wide it is before it has been on the screen once.
    static bool _fresh;
    // The tab chosen with Q / E or the shoulder buttons, -1 for none.
    static int _at = -1;

    internal static bool Visible => _bar && _bar.gameObject.activeInHierarchy;
    static TMP_FontAsset _bold, _regular;

    static TMP_FontAsset Font(string name)
    {
        if (GameResources.GetFont(name) is { } f && f) return f;
        foreach (var a in Resources.FindObjectsOfTypeAll<TMP_FontAsset>())
            if (a.name == name) return a;
        return null;
    }

    // The pause menu opened.
    public static void Show()
    {
        if (!Config.PauseBar) return;
        var pm = PauseMenu._instance;
        if (!pm) return;
        var panel = pm.transform.Find("Panel");
        if (!panel) return;
        if (_menu != pm.Pointer || !_bar) Build(panel);
        _menu = pm.Pointer;
        Refresh();
        _bar.gameObject.SetActive(true);
        _fresh = true;
        _at = -1;
    }

    public static void Hide()
    {
        Own(false);
        if (_bar) _bar.gameObject.SetActive(false);
    }

    static void Build(Transform panel)
    {
        Tabs.Clear();
        _bold = Font("RobotoCondensed-Bold SDF") ?? TMP_Settings.defaultFontAsset;
        _regular = Font("Montserrat-Regular SDF") ?? TMP_Settings.defaultFontAsset;
        if (panel.Find("ModernPauseBar") is { } old) Object.DestroyImmediate(old.gameObject);

        // The game's strip and buttons out of sight (the buttons still there for the gamepad and the tabs).
        _strip = panel.Find("MenuBottomStrip")?.gameObject;
        if (_strip) _strip.SetActive(false);
        var bottom = panel.Find("BottomMenuPanel");
        if (bottom)
        {
            _buttons = bottom.GetComponent<CanvasGroup>();
            if (!_buttons) _buttons = bottom.gameObject.AddComponent<CanvasGroup>();
            _buttons.alpha = 0;
            _buttons.blocksRaycasts = false;
        }

        _bar = new GameObject("ModernPauseBar").AddComponent<RectTransform>();
        _bar.SetParent(panel, false);
        // (Under the options and the other pages the menu opens over it.)
        _bar.SetSiblingIndex(bottom ? bottom.GetSiblingIndex() + 1 : 0);
        _bar.anchorMin = new Vector2(0, 0);
        _bar.anchorMax = new Vector2(1, 1);
        _bar.offsetMin = _bar.offsetMax = Vector2.zero;
        // Over the game's own strip; the bar hides itself under the menu's pages.
        var cv = _bar.gameObject.AddComponent<Canvas>();
        cv.overrideSorting = true;
        cv.sortingOrder = 5;
        _bar.gameObject.AddComponent<GraphicRaycaster>();

        // The band: dark, a little see-through, a faint line under it.
        var band = Img("Band", _bar, new Color(0.03f, 0.02f, 0.02f, 0.86f));
        Top(band.rectTransform, 0, Height);
        var rule = Img("Rule", band.transform, new Color(1, 1, 1, 0.07f));
        var rr = rule.rectTransform;
        rr.anchorMin = Vector2.zero;
        rr.anchorMax = new Vector2(1, 0);
        rr.pivot = new Vector2(0.5f, 0);
        rr.sizeDelta = new Vector2(0, 2);

        _clock = Text("Clock", band.transform, _regular, 19, 0.3f, TextAlignmentOptions.MidlineLeft);
        _clock.color = new Color(1, 1, 1, 0.75f);
        Place(_clock.rectTransform, new Vector2(0, 0.5f), new Vector2(48, 0), new Vector2(400, 40), new Vector2(0, 0.5f));

        // The tabs: the menu's own buttons that are shown (Back is the Resume hint, Quit stands apart).
        var left = panel.Find("BottomMenuPanel/LeftPanel");
        if (left)
            for (var i = 0; i < left.childCount; i++)
            {
                var b = left.GetChild(i);
                if (b.name == "BackButton") continue;
                Tabs.Add(MakeTab(band.transform, b.gameObject, false));
            }
        if (HelpPage.Available)
        {
            var help = MakeTab(band.transform, null, false);
            help.Go = () => HelpPage.Open();
            Tabs.Add(help);
        }
        var quit = panel.Find("BottomMenuPanel/RightPanel/QuitButton");
        if (quit) _quit = MakeTab(band.transform, quit.gameObject, true);
        var back = left ? left.Find("BackButton") : null;

        _mark = Img("Mark", band.transform, Red).rectTransform;
        _mark.anchorMin = _mark.anchorMax = new Vector2(0.5f, 0);
        _mark.pivot = new Vector2(0.5f, 0);
        _mark.sizeDelta = new Vector2(40, 3);

        _prevKey = Key(band.transform);
        _nextKey = Key(band.transform);

        // How to go back to the game, bottom right.
        _resume = Text("Resume", _bar, _regular, 17, 0.4f, TextAlignmentOptions.MidlineRight);
        _resume.color = new Color(1, 1, 1, 0.7f);
        Place(_resume.rectTransform, new Vector2(1, 0), new Vector2(-48, 26), new Vector2(500, 30), new Vector2(1, 0));
        if (back)
        {
            _back = new Tab { Rt = _resume.rectTransform, T = _resume, Src = back.gameObject };
            _resume.raycastTarget = true;
            var bb = _resume.gameObject.AddComponent<Button>();
            bb.transition = Selectable.Transition.None;
            bb.navigation = new Navigation { mode = Navigation.Mode.None };
            bb.onClick.AddListener((UnityAction)(() => Core.Safe(() => Press(_back))));
        }
        _markX = float.NaN;
    }

    static Tab MakeTab(Transform parent, GameObject src, bool right)
    {
        var t = new Tab { Src = src, Right = right };
        t.T = Text("Tab", parent, _bold, 25, 1.5f, TextAlignmentOptions.Center);
        t.T.fontStyle = FontStyles.UpperCase;
        t.T.raycastTarget = true;
        t.Rt = t.T.rectTransform;
        t.Rt.anchorMin = t.Rt.anchorMax = new Vector2(right ? 1 : 0.5f, 0.5f);
        t.Rt.pivot = new Vector2(0.5f, 0.5f);
        var b = t.T.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        b.navigation = new Navigation { mode = Navigation.Mode.None };
        b.onClick.AddListener((UnityAction)(() => Core.Safe(() => Press(t))));
        return t;
    }

    static TextMeshProUGUI Key(Transform parent)
    {
        var plate = Img("Key", parent, new Color(1, 1, 1, 0.1f));
        plate.sprite = Gfx.Rounded(4);
        plate.type = Image.Type.Sliced;
        var r = plate.rectTransform;
        r.anchorMin = r.anchorMax = new Vector2(0.5f, 0.5f);
        r.sizeDelta = new Vector2(30, 26);
        var t = Text("Glyph", r, _bold, 16, 0.5f, TextAlignmentOptions.Center);
        t.rectTransform.anchorMin = Vector2.zero;
        t.rectTransform.anchorMax = Vector2.one;
        t.rectTransform.sizeDelta = Vector2.zero;
        t.color = new Color(1, 1, 1, 0.8f);
        return t;
    }

    // Names, which tabs are there (Players and Save come and go with the game's mode), places and the clock.
    static void Refresh()
    {
        foreach (var t in Tabs)
        {
            var on = t.Go != null || t.Src && t.Src.activeSelf;
            t.T.gameObject.SetActive(on);
            if (on) t.T.text = t.Go != null ? "Help" : Name(t.Src);
        }
        if (_quit != null && _quit.Src) _quit.T.text = Name(_quit.Src);
        var shown = Tabs.Where(t => t.T.gameObject.activeSelf).ToList();
        const float gap = 56;
        var widths = shown.Select(t => t.T.GetPreferredValues(t.T.text.ToUpperInvariant()).x).ToList();
        var total = widths.Sum() + gap * Mathf.Max(0, shown.Count - 1);
        var x = -total / 2;
        for (var i = 0; i < shown.Count; i++)
        {
            shown[i].Rt.sizeDelta = new Vector2(widths[i] + 24, Height);
            shown[i].Rt.anchoredPosition = new Vector2(x + widths[i] / 2, 0);
            x += widths[i] + gap;
        }
        var pad = Gamepad.current != null && Gamepad.current.wasUpdatedThisFrame;
        _prevKey.text = pad ? "LB" : "Q";
        _nextKey.text = pad ? "RB" : "E";
        foreach (var k in new[] { _prevKey, _nextKey }) k.transform.parent.GetComponent<RectTransform>().sizeDelta = new Vector2(pad ? 40 : 30, 26);
        _prevKey.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(-total / 2 - 48, 0);
        _nextKey.transform.parent.GetComponent<RectTransform>().anchoredPosition = new Vector2(total / 2 + 48, 0);
        if (_quit != null)
        {
            var w = _quit.T.GetPreferredValues(_quit.T.text.ToUpperInvariant()).x;
            _quit.Rt.sizeDelta = new Vector2(w + 24, Height);
            _quit.Rt.anchoredPosition = new Vector2(-48 - w / 2, 0);
        }
        if (_back != null) _resume.text = $"RESUME   <color=#ffffff99><size=15>{(pad ? "B" : "ESC")}</size></color>";

        // (The game's clock stands still while the menu is open, so it is read once.)
        try
        {
            var tod = Sons.Environment.TimeOfDayHolder.GetTimeOfDay();
            var h = tod.Hours;
            var m = tod.Minutes;
            _clock.text = $"DAY {tod.Days + 1}   <color=#ffffff55>·</color>   {(h % 12 == 0 ? 12 : h % 12)}:{m:00} {(h < 12 ? "AM" : "PM")}";
        }
        catch { _clock.text = ""; }
        _markX = float.NaN;
    }

    static string Name(GameObject src)
    {
        // (The button's name, not the key glyph drawn before it.)
        var t = src.transform.Find("ContentPanel/TextBase")?.GetComponent<TMP_Text>() ?? src.GetComponentInChildren<TMP_Text>(true);
        var s = t ? t.text : src.name;
        return System.Text.RegularExpressions.Regex.Replace(s ?? "", "<[^>]*>", "").Trim();
    }

    // The help tab is chosen with the gamepad: the game keeps one of its own buttons selected, and A must not press that one.
    static bool _ours;

    static void Own(bool on)
    {
        if (_ours == on) return;
        _ours = on;
        if (EventSystem.current) EventSystem.current.sendNavigationEvents = !on;
    }

    static void Press(Tab t)
    {
        if (t?.Go != null)
        {
            Own(false);
            t.Go();
            return;
        }
        if (t?.Src && t.Src.GetComponent<Button>() is { } b && b.interactable) b.onClick.Invoke();
    }

    // Each frame: hover, the keys, the mark under the tab in hand. Under the pages that the menu opens over it, it hides.
    public static void Tick()
    {
        if (!_bar) return;
        var pm = PauseMenu._instance;
        var up = pm && PauseMenu.IsActive && pm.Pointer == _menu && !pm._optionsMenuActive && !pm._playersMenuActive && !pm._saveMenuActive && !pm._loadMenuActive && !HelpPage.IsBusy;
        if (_bar.gameObject.activeSelf != up) _bar.gameObject.SetActive(up);
        if (!up)
        {
            Own(false);
            return;
        }
        if (_fresh && _bar.gameObject.activeInHierarchy)
        {
            _fresh = false;
            Refresh();
        }
        var shown = Tabs.Where(t => t.T.gameObject.activeSelf).ToList();
        if (shown.Count == 0) return;

        var mouse = Mouse.current;
        var p = mouse != null ? mouse.position.ReadValue() : default;
        var sel = EventSystem.current ? EventSystem.current.currentSelectedGameObject : null;
        foreach (var t in shown.Append(_quit).Append(_back))
        {
            if (t == null) continue;
            t.Over = Application.isFocused && RectTransformUtility.RectangleContainsScreenPoint(t.Rt, p, null) || !_ours && sel && t.Src && sel == t.Src;
        }

        // Q / E and the shoulders step through the tabs, Enter opens the page. (A gamepad's A presses what is selected, as usual.)
        if (Application.isFocused)
        {
            var k = Keyboard.current;
            var pad = Gamepad.current;
            var step = 0;
            if (k != null && k.qKey.wasPressedThisFrame || pad != null && pad.leftShoulder.wasPressedThisFrame) step = -1;
            if (k != null && k.eKey.wasPressedThisFrame || pad != null && pad.rightShoulder.wasPressedThisFrame) step = 1;
            // (On the help tab the stick's way through the game's buttons is closed, so the D-pad steps too.)
            if (_ours && pad != null && step == 0) step = (pad.dpad.right.wasPressedThisFrame ? 1 : 0) - (pad.dpad.left.wasPressedThisFrame ? 1 : 0);
            if (step != 0)
            {
                _at = _at < 0 ? step > 0 ? 0 : shown.Count - 1 : (_at + step + shown.Count) % shown.Count;
                if (pad != null && pad.wasUpdatedThisFrame && EventSystem.current && shown[_at].Src) EventSystem.current.SetSelectedGameObject(shown[_at].Src);
            }
            var a = _ours && pad != null && pad.buttonSouth.wasPressedThisFrame;
            if (_at >= 0 && _at < shown.Count && (a || k != null && (k.enterKey.wasPressedThisFrame || k.numpadEnterKey.wasPressedThisFrame))) Press(shown[_at]);
        }

        // The mark under the tab in hand: the one pointed at, else the one chosen with the keys.
        var over = shown.FindIndex(t => t.Over);
        if (over >= 0) _at = over;
        var cur = _at >= 0 && _at < shown.Count ? shown[_at] : null;
        // (Last: a page that A just opened has closed that way itself.)
        if (!HelpPage.IsBusy) Own(cur?.Go != null && Sons.Input.InputSystem.IsGamePad);
        _mark.gameObject.SetActive(cur != null);
        var goalX = cur?.Rt.anchoredPosition.x ?? _markX;
        var goalW = cur != null ? cur.Rt.sizeDelta.x - 24 : _markW;
        var dt = Mathf.Min(Time.unscaledDeltaTime, 0.1f);
        var k2 = 1 - Mathf.Exp(-dt * 18);
        if (float.IsNaN(_markX)) { _markX = goalX; _markW = goalW; }
        else { _markX = Mathf.Lerp(_markX, goalX, k2); _markW = Mathf.Lerp(_markW, goalW, k2); }
        _mark.anchoredPosition = new Vector2(_markX, 14);
        _mark.sizeDelta = new Vector2(_markW, 3);

        foreach (var t in shown.Append(_quit))
        {
            if (t == null) continue;
            var target = cur != null && t == cur ? 1 : t.Over ? 0.75f : 0;
            t.Hover = Mathf.Lerp(t.Hover, target, 1 - Mathf.Exp(-dt * 14));
            var c = t.Right && t.Over ? Color.Lerp(Color.white, Red, 0.6f) : Color.white;
            t.T.color = new Color(c.r, c.g, c.b, 0.5f + 0.5f * t.Hover);
        }
        if (_back != null) _resume.color = new Color(1, 1, 1, _back.Over ? 1 : 0.7f);
    }

    // The world left: the next pause menu is a new one.
    public static void Clear()
    {
        Own(false);
        Tabs.Clear();
        _quit = _back = null;
        _bar = null;
        _menu = IntPtr.Zero;
    }

    static Image Img(string name, Transform parent, Color c)
    {
        var i = new GameObject(name).AddComponent<Image>();
        i.transform.SetParent(parent, false);
        i.color = c;
        i.raycastTarget = false;
        return i;
    }

    static TextMeshProUGUI Text(string name, Transform parent, TMP_FontAsset font, float size, float spacing, TextAlignmentOptions align)
    {
        var t = Gfx.Text(name, parent, size, align);
        if (font) t.font = font;
        t.characterSpacing = spacing;
        return t;
    }

    static void Top(RectTransform r, float y, float h)
    {
        r.anchorMin = new Vector2(0, 1);
        r.anchorMax = new Vector2(1, 1);
        r.pivot = new Vector2(0.5f, 1);
        r.anchoredPosition = new Vector2(0, -y);
        r.sizeDelta = new Vector2(0, h);
    }

    static void Place(RectTransform r, Vector2 anchor, Vector2 at, Vector2 size, Vector2 pivot)
    {
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = at;
        r.sizeDelta = size;
    }
}
