using System.Diagnostics;
using System.Globalization;
using Endnight.Utilities;
using Sons.Gameplay.GPS;
using Sons.Input;
using TheForest.Utils;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpandedCore;

/// <summary>
/// The GPS held close to the eyes: the whole island, to zoom, move and mark. It has its own simple buttons, which only ask where the
/// cursor is, so that mouse, touch and gamepad all go the same way and nothing depends on the menus of the game.
/// All places are in units of a screen 1080 high, from its middle.
/// </summary>
internal static class MapScreen
{
    private const float High = 1080f;
    private const float BodyWidth = 1560f, BodyHeight = 1010f;
    private const float MapWidth = 1180f, MapHeight = 920f, MapX = -165f, MapY = 20f;
    private const float PanelX = 602f;
    private const float OpenTime = 0.25f;
    private const float FirstZoom = 3f;
    private const float WheelStep = 1.25f;
    private const float DragFrom = 6f;
    private const float StrokeStep = 4f;
    private const float StrokeTolerance = 1.5f;
    private const float MessageTime = 4f;
    private const float PinsEvery = 1f;
    private const float LongestLetGo = 1.5f;
    private const float RepeatAfter = 0.4f, RepeatEvery = 0.06f;
    private const int MostStrokePoints = 2000;

    private enum Tool
    {
        Move,
        Symbol,
        Text,
        Pen,
        Erase,
    }

    /// <summary>What the player does in one frame, no matter with what.</summary>
    private struct Hands
    {
        public Vector2 Cursor;
        public bool Press, Hold, Release;
        public Vector2 Pan;
        public float Zoom;
        public bool Cancel, Erase, Undo, Enter, Backspace;
        public int ToolStep, SymbolStep, ColorStep;
        public string Typed;
    }

    private sealed class Button
    {
        public string Name;
        public Rect Area;
        public Action Click;
        public Graphic Back;
        public Func<bool> Chosen;
        public bool Key; // On the keyboard for the gamepad.
        public Color Color = Normal;
        public bool Shown = true;
    }

    private static readonly Color Body = new(0.09f, 0.1f, 0.11f), Edge = new(0.2f, 0.22f, 0.23f), Normal = new(0.17f, 0.19f, 0.2f), Over = new(0.28f, 0.31f, 0.33f), Chosen = new(0.86f, 0.5f, 0.14f);
    private static readonly Color Words = new(0.9f, 0.92f, 0.9f), Quiet = new(0.6f, 0.64f, 0.63f), Ground = new(0.1f, 0.13f, 0.12f);
    private static readonly string[] Rows = { "1234567890", "qwertyuiop", "asdfghjkl", "zxcvbnm-!?" };
    private static readonly string[] Quick = { "Base", "Loot", "Danger", "Meet here", "Cave", "Camp" };

    private static readonly List<Button> Buttons = new();
    private static readonly Queue<Hands> Pretended = new();
    private static readonly List<GameObject> IslandPieces = new();
    private static readonly List<RawImage> PinPictures = new();
    private static readonly List<RawImage> People = new();
    private static readonly List<(float X, float Z)> Stroke = new();
    private static readonly List<RectTransform> StrokePieces = new();

    private static GameObject _root;
    private static CanvasGroup _fade;
    private static RectTransform _body, _island, _marksBox, _pinsBox, _strokeBox;
    private static RawImage _cursor, _ring;
    private static GameObject _typeBox, _keysBox;
    private static Text _typeText, _hint, _count;
    private static MapPictures _marks;
    private static MapView _view;
    private static GPSTrackerSystem _gps;

    private static Tool _tool = Tool.Symbol;
    private static int _shape, _color = 1;
    private static Vector2 _at;
    private static bool _pad;
    private static bool _open, _letGo;
    private static float _openedAt, _closedAt, _nextPins;
    private static (Vector2 Middle, float Height)? _from;
    private static string _message;
    private static float _messageUntil;

    private static int _selected, _dragged;
    private static bool _pressedMap, _moved;
    private static Vector2 _pressedAt, _lastAt;
    private static bool _typing;
    private static string _typed = "";
    private static int _typingFor;
    private static (int X, int Z) _typingAt;
    private static float _backspaceAt;

    public static bool IsOpen => _open;

    /// <summary>Also just after closing, until the buttons are let go.</summary>
    public static bool IsBusy => _open || _letGo;

    /// <summary>Where the cursor is on the map, for pings. Null while something is being written.</summary>
    public static (int X, int Z)? Pointed => _open && !_typing && OnMap(_at) ? PlaceAt(_at) : null;

    // ---- building it, once ----

    public static void Build()
    {
        if (_root != null)
            return;
        Buttons.Clear();
        // Off while it is built, so that nothing takes the player's controls yet.
        _root = new GameObject("Expanded map") { layer = 5 };
        _root.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_root);
        var canvas = _root.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 900;
        var scaler = _root.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920f, High);
        scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
        scaler.matchWidthOrHeight = 1f;
        // As RedLoader does it for its own windows: free the mouse, and keep the game from hearing the keys.
        var mouse = _root.AddComponent<InputCursorState>();
        mouse._enabled = true;
        mouse._hardwareCursor = true;
        mouse._priority = 100;
        _root.AddComponent<InputActionMapState>()._applyState = InputState.Console;

        var all = _root.transform;
        _fade = _root.AddComponent<CanvasGroup>();
        MapArt.Picture(all, "dark", MapArt.Plain, new Color(0f, 0f, 0f, 0.55f), 0f, 0f, 6000f, 3000f);
        _body = MapArt.Box(all, "body", 0f, 0f, BodyWidth, BodyHeight);
        MapArt.Panel(_body, "edge", Edge, 0f, 0f, BodyWidth + 12f, BodyHeight + 12f, 52f);
        MapArt.Panel(_body, "case", Body, 0f, 0f, BodyWidth, BodyHeight, 46f);

        var window = MapArt.Box(_body, "map", MapX, MapY, MapWidth, MapHeight);
        window.gameObject.AddComponent<RectMask2D>();
        MapArt.Picture(window, "ground", MapArt.Plain, Ground, 0f, 0f, MapWidth, MapHeight);
        _island = MapArt.Box(window, "island");
        _strokeBox = MapArt.Box(window, "stroke");
        _marksBox = MapArt.Box(window, "markings");
        _pinsBox = MapArt.Box(window, "pins");
        _ring = MapArt.Symbol(window, "ring", Symbols.Find("ring"), new Color(1f, 1f, 1f, 0.7f), 0f, 0f, 92f);

        MapArt.Words(_body, "title", "GPS MAP", 26, Words, PanelX, 462f, 270f, 40f, TextAnchor.MiddleLeft);
        _count = MapArt.Words(_body, "count", "", 20, Quiet, PanelX, 462f, 270f, 40f, TextAnchor.MiddleRight);
        _hint = MapArt.Words(_body, "hint", "", 21, Quiet, MapX, -473f, MapWidth, 36f, TextAnchor.MiddleLeft);

        var tools = new[] { "tool-move", "pin", "tool-text", "tool-pen", "tool-erase" };
        for (var i = 0; i < tools.Length; i++)
        {
            var tool = (Tool)i;
            Picture(tools[i], $"tool {tool}", PanelX - 112f + i * 56f, 404f, 52f, () => Choose(tool), () => _tool == tool, Words);
        }

        for (var i = 0; i < Symbols.ForPlayers; i++)
        {
            var shape = i;
            Picture(Symbols.Names[i], $"symbol {Symbols.Names[i]}", PanelX - 105f + i % 4 * 70f, 324f - i / 4 * 70f, 64f, () => ChooseShape(shape), () => _shape == shape, Color.white);
        }

        for (var i = 0; i < Mark.Colors; i++)
        {
            var color = i;
            Picture("dot", $"color {MapArt.ColorNames[i]}", PanelX - 112f + i % 5 * 56f, 36f - i / 5 * 56f, 52f, () => ChooseColor(color), () => _color == color, MapArt.Colors[i]);
        }

        Label("zoom out", "-", PanelX - 105f, -96f, 64f, 52f, () => _view.ZoomAt(0f, 0f, 1f / 1.6f));
        Label("zoom in", "+", PanelX - 35f, -96f, 64f, 52f, () => _view.ZoomAt(0f, 0f, 1.6f));
        Picture("tool-undo", "undo", PanelX + 35f, -96f, 60f, () => Say(MapMarks.Undo()), null, Words);
        Picture("player", "me", PanelX + 105f, -96f, 60f, LookAtMe, null, Words);
        Label("close", "Close", PanelX, -164f, 274f, 52f, Close);

        BuildTyping();
        _cursor = MapArt.Symbol(_body, "cursor", Symbols.Find("cursor"), Color.white, 0f, 0f, 44f);
        // The tip of the arrow is the place that counts.
        _cursor.rectTransform.pivot = new Vector2(0.15f, 0.93f);
        CoreLog.Info($"map: the zoomed map is built, {Buttons.Count} buttons");
    }

    private static void BuildTyping()
    {
        var box = MapArt.Box(_body, "typing", MapX, -330f);
        _typeBox = box.gameObject;
        MapArt.Panel(box, "back", Edge, 0f, 0f, 760f, 76f, 16f);
        MapArt.Panel(box, "field", Body, 0f, 0f, 748f, 64f, 12f);
        _typeText = MapArt.Words(box, "text", "", 30, Words, 0f, 0f, 700f, 60f, TextAnchor.MiddleLeft);
        // The letters for the gamepad and the touch screen, above the field.
        var keys = MapArt.Box(box, "keys", 0f, 205f);
        _keysBox = keys.gameObject;
        MapArt.Panel(keys, "back", Body, 0f, 0f, 760f, 326f, 18f);
        for (var row = 0; row < Rows.Length; row++)
        {
            for (var column = 0; column < Rows[row].Length; column++)
            {
                var letter = Rows[row][column].ToString();
                Key(keys, letter, letter.ToUpperInvariant(), (column - (Rows[row].Length - 1) / 2f) * 58f - 80f, 130f - row * 54f, 54f, () => Letter(_typed == "" ? letter.ToUpperInvariant() : letter));
            }
        }

        Key(keys, "backspace", "<", 262f, 130f, 100f, Backspace);
        Key(keys, "space", "space", 262f, 76f, 100f, () => Letter(" "));
        Key(keys, "cancel", "Cancel", 262f, -32f + 54f, 100f, StopTyping);
        Key(keys, "done", "Done", 262f, -32f, 100f, FinishTyping);
        for (var i = 0; i < Quick.Length; i++)
        {
            var word = Quick[i];
            Key(keys, $"quick {word}", word, (i - 2.5f) * 122f, -108f, 116f, () =>
            {
                _typed = word;
                FinishTyping();
            });
        }
    }

    private static void Key(RectTransform keys, string name, string text, float x, float y, float width, Action click)
    {
        var place = keys.anchoredPosition + _typeBox.GetComponent<RectTransform>().anchoredPosition;
        var back = MapArt.Panel(keys, name, Normal, x, y, width, 48f, 10f);
        MapArt.Words(back.transform, "text", text, 24, Words, 0f, 0f, width, 48f, TextAnchor.MiddleCenter);
        Buttons.Add(new Button { Name = $"key {name}", Area = Around(place.x + x, place.y + y, width, 48f), Click = click, Back = back, Key = true });
    }

    private static void Label(string name, string text, float x, float y, float width, float height, Action click)
    {
        var back = MapArt.Panel(_body, name, Normal, x, y, width, height, 12f);
        MapArt.Words(back.transform, "text", text, 26, Words, 0f, 0f, width, height, TextAnchor.MiddleCenter);
        Buttons.Add(new Button { Name = name, Area = Around(x, y, width, height), Click = click, Back = back });
    }

    private static void Picture(string symbol, string name, float x, float y, float size, Action click, Func<bool> chosen, Color color)
    {
        var back = MapArt.Panel(_body, name, Normal, x, y, size, size, 12f);
        MapArt.Symbol(back.transform, "picture", Symbols.Find(symbol), color, 0f, 0f, size - 8f);
        Buttons.Add(new Button { Name = name, Area = Around(x, y, size, size), Click = click, Back = back, Chosen = chosen });
    }

    private static Rect Around(float x, float y, float width, float height) => new(x - width / 2f, y - height / 2f, width, height);

    // ---- opening and closing ----

    /// <returns>For the tests: begins with PASS or FAIL.</returns>
    public static string Open(GPSTrackerSystem gps)
    {
        if (_root == null)
            return "FAIL the zoomed map is not built yet";
        if (_open)
            return "PASS it was open already";
        _gps = gps;
        var size = MapDevice.WorldSize(gps);
        if (size.x < 100f || size.y < 100f)
            size = new Vector2(4000f, 4000f);
        var island = MapDevice.Island(gps);
        if (island.Count == 0)
            CoreLog.Fail("map: the picture of the island was not found on the GPS");
        _view = new MapView(MapWidth, MapHeight, size.x, size.y);
        ShowIsland(island);
        // At zoom 1 one unit in the boxes is one unit of the screen, and the boxes are scaled when the player zooms.
        var scale = _view.Scale;
        if (_marks == null)
            _marks = new MapPictures(_marksBox, (x, z) => new Vector2(x * scale, z * scale), null);
        LookAtMe();
        (_open, _letGo) = (true, false);
        _openedAt = Time.unscaledTime;
        _from = MapDevice.SeenAt(gps);
        _nextPins = 0f;
        _selected = _dragged = 0;
        _pressedMap = _typing = false;
        _message = null;
        _at = new Vector2(MapX, MapY);
        _pad = Sons.Input.InputSystem.IsGamePad;
        var hints = new[] { Pings.OnMapHint(_pad), PeaceCall.OnMapHint(_pad) }.Where(h => h != null).ToList();
        if (hints.Count > 0)
            Say(string.Join(". ", hints));
        Pretended.Clear();
        ClearStroke();
        _root.SetActive(true);
        Draw();
        return $"PASS open, {island.Count} picture(s) of the island";
    }

    private static void ShowIsland(List<MapDevice.Piece> pieces)
    {
        foreach (var old in IslandPieces)
            UnityEngine.Object.Destroy(old);
        IslandPieces.Clear();
        foreach (var piece in pieces)
        {
            var (low, high) = (piece.Low * _view.Scale, piece.High * _view.Scale);
            var picture = MapArt.Picture(_island, "island", MapArt.Plain, piece.Color, (low.x + high.x) / 2f, (low.y + high.y) / 2f, Mathf.Abs(high.x - low.x), Mathf.Abs(high.y - low.y));
            picture.texture = piece.Texture;
            picture.uvRect = piece.Uv;
            IslandPieces.Add(picture.gameObject);
        }
    }

    public static void Close()
    {
        if (!_open)
            return;
        if (_typing)
            StopTyping();
        (_open, _letGo) = (false, true);
        _closedAt = Time.unscaledTime;
        _fade.alpha = 0f;
        ClearStroke();
    }

    /// <summary>Back to the main menu: at once.</summary>
    public static void CloseNow()
    {
        Close();
        _letGo = false;
        if (_root != null)
            _root.SetActive(false);
        _gps = null;
    }

    public static void Update(float now)
    {
        if (!_open)
        {
            // Otherwise the same press that closed the map would open the game's menu, or make the player crouch.
            if (AnyHeld() && Time.unscaledTime - _closedAt < LongestLetGo)
                return;
            CloseNow();
            return;
        }

        // Knocked down, or the game put the GPS away.
        if (_gps == null || !_gps.isActiveAndEnabled)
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

        if (_typing)
            Type(hands);
        else
            Work(hands);
        if (_open)
            Draw();
    }

    // ---- the hands ----

    private static bool AnyHeld()
    {
        var (keys, pad) = (Keyboard.current, Gamepad.current);
        return (keys != null && keys.escapeKey.isPressed) || (pad != null && (pad.buttonEast.isPressed || pad.buttonSouth.isPressed)) || UnityEngine.Input.GetMouseButton(0);
    }

    private static float UnitsPerPixel => High / Screen.height;

    private static Hands ReadHands()
    {
        var hands = new Hands { Typed = "" };
        var time = Time.unscaledDeltaTime;
        var pad = Gamepad.current;
        if (pad != null)
        {
            var move = Stick(pad.leftStick.x.ReadValue(), pad.leftStick.y.ReadValue());
            var pan = Stick(pad.rightStick.x.ReadValue(), pad.rightStick.y.ReadValue());
            var zoom = pad.rightTrigger.ReadValue() - pad.leftTrigger.ReadValue();
            hands.Press = pad.buttonSouth.wasPressedThisFrame;
            hands.Hold = pad.buttonSouth.isPressed;
            hands.Release = pad.buttonSouth.wasReleasedThisFrame;
            hands.Cancel = pad.buttonEast.wasPressedThisFrame;
            hands.Erase = hands.Backspace = pad.buttonWest.wasPressedThisFrame;
            hands.Undo = hands.Enter = pad.buttonNorth.wasPressedThisFrame;
            hands.ToolStep = Step(pad.leftShoulder, pad.rightShoulder);
            hands.SymbolStep = Step(pad.dpad.left, pad.dpad.right);
            hands.ColorStep = Step(pad.dpad.up, pad.dpad.down);
            hands.Pan = -pan * (1100f * time);
            hands.Zoom = Mathf.Abs(zoom) > 0.1f ? zoom * time * 7f : 0f;
            if (move != Vector2.zero || pan != Vector2.zero || hands.Zoom != 0f || hands.Press || hands.Cancel || hands.Erase || hands.Undo || hands.ToolStep != 0 || hands.SymbolStep != 0 || hands.ColorStep != 0)
                _pad = true;
            _at += move * (950f * time);
        }

        Vector2 mouse = UnityEngine.Input.mousePosition;
        if (mouse != _lastMouse || UnityEngine.Input.GetMouseButtonDown(0))
        {
            // The first frame only says where the mouse has been all the time.
            if (_lastMouse != NoMouse)
                _pad = false;
            _mouseMoved = _lastMouse == NoMouse ? Vector2.zero : mouse - _lastMouse;
            _lastMouse = mouse;
        }
        else
        {
            _mouseMoved = Vector2.zero;
        }

        var keys = Keyboard.current;
        if (!_pad)
        {
            _at = (mouse - new Vector2(Screen.width, Screen.height) / 2f) * UnitsPerPixel / _body.localScale.x;
            hands.Press |= UnityEngine.Input.GetMouseButtonDown(0);
            hands.Hold |= UnityEngine.Input.GetMouseButton(0);
            hands.Release |= UnityEngine.Input.GetMouseButtonUp(0);
            hands.Zoom += UnityEngine.Input.mouseScrollDelta.y;
            if (UnityEngine.Input.GetMouseButton(1) || UnityEngine.Input.GetMouseButton(2))
                hands.Pan += _mouseMoved * UnitsPerPixel;
        }

        if (keys != null)
        {
            hands.Cancel |= keys.escapeKey.wasPressedThisFrame;
            hands.Enter |= keys.enterKey.wasPressedThisFrame || keys.numpadEnterKey.wasPressedThisFrame;
            hands.Backspace |= Repeats(keys.backspaceKey);
            hands.Erase |= keys.deleteKey.wasPressedThisFrame;
            hands.Undo |= keys.ctrlKey.isPressed && keys.zKey.wasPressedThisFrame;
            if (_typing)
                hands.Typed = UnityEngine.Input.inputString ?? "";
        }

        _at = new Vector2(Mathf.Clamp(_at.x, -BodyWidth / 2f, BodyWidth / 2f), Mathf.Clamp(_at.y, -BodyHeight / 2f, BodyHeight / 2f));
        hands.Cursor = _at;
        return hands;
    }

    private static readonly Vector2 NoMouse = new(-9999f, -9999f);
    private static Vector2 _lastMouse = NoMouse, _mouseMoved;

    private static Vector2 Stick(float x, float y)
    {
        const float dead = 0.18f;
        var stick = new Vector2(x, y);
        var far = stick.magnitude;
        if (far < dead)
            return Vector2.zero;
        // Slow near the middle: small places need a calm cursor.
        var strength = Mathf.Min(1f, (far - dead) / (1f - dead));
        return stick / far * (strength * strength);
    }

    private static int Step(UnityEngine.InputSystem.Controls.ButtonControl back, UnityEngine.InputSystem.Controls.ButtonControl forth) =>
        (forth.wasPressedThisFrame ? 1 : 0) - (back.wasPressedThisFrame ? 1 : 0);

    private static bool Repeats(UnityEngine.InputSystem.Controls.ButtonControl key)
    {
        var now = Time.unscaledTime;
        if (key.wasPressedThisFrame)
        {
            _backspaceAt = now + RepeatAfter;
            return true;
        }

        if (!key.isPressed || now < _backspaceAt)
            return false;
        _backspaceAt = now + RepeatEvery;
        return true;
    }

    // ---- working on the map ----

    private static bool OnMap(Vector2 cursor) => Mathf.Abs(cursor.x - MapX) < MapWidth / 2f && Mathf.Abs(cursor.y - MapY) < MapHeight / 2f;

    /// <summary>From the middle of the map's window.</summary>
    private static Vector2 InMap(Vector2 cursor) => cursor - new Vector2(MapX, MapY);

    private static (int X, int Z) PlaceAt(Vector2 cursor)
    {
        var (x, z) = _view.ToWorld(InMap(cursor).x, InMap(cursor).y);
        return (Mathf.Clamp(Mathf.RoundToInt(x), -Mark.Edge, Mark.Edge), Mathf.Clamp(Mathf.RoundToInt(z), -Mark.Edge, Mark.Edge));
    }

    private static int MarkAt(Vector2 cursor)
    {
        var (x, z) = _view.ToWorld(InMap(cursor).x, InMap(cursor).y);
        return MarkFinder.At(MapLayer.Marks, x, z, _view.Scale);
    }

    private static void Work(Hands hands)
    {
        var place = InMap(hands.Cursor);
        if (hands.Pan != Vector2.zero)
            _view.Pan(hands.Pan.x, hands.Pan.y);
        if (hands.Zoom != 0f && OnMap(hands.Cursor))
            _view.ZoomAt(place.x, place.y, Mathf.Pow(WheelStep, hands.Zoom));
        if (hands.ToolStep != 0)
            Choose((Tool)Wrap((int)_tool + hands.ToolStep, 5));
        if (hands.SymbolStep != 0)
            ChooseShape(Wrap(_shape + hands.SymbolStep, Symbols.ForPlayers));
        if (hands.ColorStep != 0)
            ChooseColor(Wrap(_color + hands.ColorStep, Mark.Colors));
        if (hands.Undo)
            Say(MapMarks.Undo());
        if (hands.Erase && OnMap(hands.Cursor))
        {
            _erased = 0;
            EraseAt(hands.Cursor, true);
        }

        if (hands.Cancel)
        {
            if (_selected != 0)
                _selected = 0;
            else
                Close();
            return;
        }

        if (hands.Press)
        {
            if (OnMap(hands.Cursor))
                PressMap(hands.Cursor);
            else
                Buttons.FirstOrDefault(b => !b.Key && b.Area.Contains(hands.Cursor))?.Click();
        }

        if (_open && _pressedMap && hands.Hold)
            HoldMap(hands.Cursor);
        if (_open && _pressedMap && (hands.Release || !hands.Hold))
            ReleaseMap(hands.Cursor);
    }

    private static int Wrap(int number, int count) => (number + count) % count;

    private static void PressMap(Vector2 cursor)
    {
        (_pressedMap, _moved, _pressedAt, _lastAt) = (true, false, cursor, cursor);
        _erased = 0;
        _dragged = _tool == Tool.Move ? MarkAt(cursor) : 0;
        if (_tool == Tool.Pen)
        {
            ClearStroke();
            Stroke.Add(_view.ToWorld(InMap(cursor).x, InMap(cursor).y));
        }
    }

    private static void HoldMap(Vector2 cursor)
    {
        if (!_moved && (cursor - _pressedAt).magnitude < DragFrom)
        {
            if (_tool == Tool.Erase)
                EraseAt(cursor, false);
            return;
        }

        _moved = true;
        switch (_tool)
        {
            case Tool.Move when _dragged != 0:
                var (x, z) = Dropped(cursor);
                _marks.Preview(MapLayer.KeyOf(_dragged), x, z);
                break;
            case Tool.Move:
                _view.Pan(cursor.x - _lastAt.x, cursor.y - _lastAt.y);
                break;
            case Tool.Erase:
                EraseAt(cursor, false);
                break;
            case Tool.Pen when (cursor - _lastAt).magnitude >= StrokeStep && Stroke.Count < MostStrokePoints:
                AddToStroke(_view.ToWorld(InMap(cursor).x, InMap(cursor).y));
                break;
            case Tool.Pen:
                return; // Counts the way since the last point.
        }

        _lastAt = cursor;
    }

    /// <summary>A mark is taken where it was pressed, not at its middle.</summary>
    private static (int X, int Z) Dropped(Vector2 cursor)
    {
        if (!MapLayer.Marks.TryGetValue(_dragged, out var mark))
            return (0, 0);
        var way = (cursor - _pressedAt) / _view.Scale;
        return (Mathf.Clamp(Mathf.RoundToInt(mark.X + way.x), -Mark.Edge, Mark.Edge), Mathf.Clamp(Mathf.RoundToInt(mark.Z + way.y), -Mark.Edge, Mark.Edge));
    }

    private static void ReleaseMap(Vector2 cursor)
    {
        _pressedMap = false;
        var place = PlaceAt(cursor);
        switch (_tool)
        {
            case Tool.Move when _dragged != 0 && _moved:
                var (x, z) = Dropped(cursor);
                if (MapLayer.Marks.TryGetValue(_dragged, out var mark))
                    Say(MapMarks.Set(_dragged, mark.MovedTo(x, z)));
                _selected = _dragged;
                break;
            case Tool.Move when _dragged != 0:
                // The second click on the same one is for its text.
                if (_selected == _dragged && MapLayer.Marks.TryGetValue(_dragged, out var again) && again.Kind != MarkKind.Line)
                    StartTyping(_dragged, (again.X, again.Z), again.Text);
                _selected = _dragged;
                break;
            case Tool.Move when !_moved:
                _selected = 0;
                break;
            case Tool.Symbol when !_moved:
                Say(MapMarks.Add(Mark.Symbol(place.X, place.Z, _shape, _color)));
                break;
            case Tool.Text when !_moved:
                var under = MarkAt(cursor);
                if (under != 0 && MapLayer.Marks[under].Kind != MarkKind.Line)
                    StartTyping(under, place, MapLayer.Marks[under].Text);
                else
                    StartTyping(0, place, "");
                break;
            case Tool.Pen:
                FinishStroke();
                break;
        }

        _dragged = 0;
    }

    private static void EraseAt(Vector2 cursor, bool say)
    {
        var id = MarkAt(cursor);
        if (id == 0 || id == _erased)
        {
            if (say && id == 0)
                Say("Nothing to erase here.");
            return;
        }

        // On a guest it stays until the host has answered: ask once.
        _erased = id;
        Say(MapMarks.Remove(id));
        if (_selected == id)
            _selected = 0;
    }

    private static int _erased;

    private static void Choose(Tool tool)
    {
        _tool = tool;
        _selected = 0;
        _pressedMap = false;
        ClearStroke();
    }

    private static void ChooseShape(int shape)
    {
        _shape = shape;
        if (_selected != 0 && MapLayer.Marks.TryGetValue(_selected, out var mark) && mark.Kind == MarkKind.Symbol)
            Say(MapMarks.Set(_selected, mark with { Shape = shape }));
        else if (_tool != Tool.Symbol)
            Choose(Tool.Symbol);
    }

    private static void ChooseColor(int color)
    {
        _color = color;
        if (_selected != 0 && MapLayer.Marks.TryGetValue(_selected, out var mark))
            Say(MapMarks.Set(_selected, mark with { Color = color }));
    }

    private static void LookAtMe()
    {
        var here = LocalPlayer.Transform.position;
        _view.Look(here.x, here.z, Mathf.Max(_view.Zoom, FirstZoom));
    }

    private static void Say(string message)
    {
        if (message == null)
            return;
        _message = message;
        _messageUntil = Time.unscaledTime + MessageTime;
    }

    // ---- lines ----

    private static void AddToStroke((float X, float Z) point)
    {
        var last = Stroke[^1];
        Stroke.Add(point);
        var scale = _view.Scale / _view.Zoom;
        var (from, to) = (new Vector2(last.X, last.Z) * scale, new Vector2(point.X, point.Z) * scale);
        var piece = MapArt.Picture(_strokeBox, "piece", MapArt.Plain, MapArt.Colors[_color], (from.x + to.x) / 2f, (from.y + to.y) / 2f, (to - from).magnitude, 6f / _view.Zoom).rectTransform;
        piece.localRotation = Quaternion.Euler(0f, 0f, Mathf.Atan2(to.y - from.y, to.x - from.x) * Mathf.Rad2Deg);
        StrokePieces.Add(piece);
    }

    private static void FinishStroke()
    {
        var points = Strokes.Simplify(Stroke, StrokeTolerance / _view.Scale, Mark.MostPoints);
        for (var i = 0; i < points.Count; i++)
            points[i] = (Math.Clamp(points[i].X, -Mark.Edge, Mark.Edge), Math.Clamp(points[i].Z, -Mark.Edge, Mark.Edge));
        ClearStroke();
        if (points.Count > 1)
            Say(MapMarks.Add(Mark.Line(points, _color)));
    }

    private static void ClearStroke()
    {
        Stroke.Clear();
        foreach (var piece in StrokePieces)
        {
            if (piece != null)
                UnityEngine.Object.Destroy(piece.gameObject);
        }

        StrokePieces.Clear();
    }

    // ---- texts ----

    private static void StartTyping(int id, (int X, int Z) place, string text) =>
        (_typing, _typingFor, _typingAt, _typed, _pressedMap) = (true, id, place, text, false);

    private static void StopTyping() => _typing = false;

    private static void Letter(string letters)
    {
        foreach (var letter in letters)
        {
            if (!char.IsControl(letter) && _typed.Length < Mark.LongestText)
                _typed += letter;
        }
    }

    private static void Backspace()
    {
        if (_typed.Length > 0)
            _typed = _typed[..^(_typed.Length > 1 && char.IsLowSurrogate(_typed[^1]) ? 2 : 1)];
    }

    private static void Type(Hands hands)
    {
        if (hands.Backspace)
            Backspace();
        Letter(hands.Typed ?? "");
        if (hands.Press)
            Buttons.FirstOrDefault(b => b.Key && b.Area.Contains(hands.Cursor))?.Click();
        if (!_typing)
            return;
        if (hands.Cancel)
            StopTyping();
        else if (hands.Enter)
            FinishTyping();
    }

    private static void FinishTyping()
    {
        StopTyping();
        var text = Mark.Clean(_typed);
        if (_typingFor == 0)
        {
            if (text != "")
                Say(MapMarks.Add(Mark.Words(_typingAt.X, _typingAt.Z, _color, text)));
            return;
        }

        if (!MapLayer.Marks.TryGetValue(_typingFor, out var mark))
            Say("Somebody erased it.");
        else if (text == "" && mark.Kind == MarkKind.Text)
            Say(MapMarks.Remove(_typingFor));
        else
            Say(MapMarks.Set(_typingFor, mark with { Text = text }));
    }

    // ---- drawing ----

    private static void Draw()
    {
        var part = Mathf.Clamp01((Time.unscaledTime - _openedAt) / OpenTime);
        var ease = 1f - (1f - part) * (1f - part) * (1f - part);
        var full = Mathf.Min(1f, High * Screen.width / Screen.height / (BodyWidth + 30f));
        var (middle, small) = _from is { } seen ? (seen.Middle * High, Mathf.Clamp(seen.Height, 0.05f, 1f)) : (Vector2.zero, 0.4f);
        _body.localScale = Vector3.one * Mathf.Lerp(small, full, ease);
        _body.anchoredPosition = Vector2.Lerp(middle, Vector2.zero, ease);
        _fade.alpha = Mathf.Lerp(0.3f, 1f, ease);

        var origin = _view.ToScreen(0f, 0f);
        foreach (var box in new[] { _island, _marksBox, _strokeBox })
        {
            box.localScale = new Vector3(_view.Zoom, _view.Zoom, 1f);
            box.anchoredPosition = new Vector2(origin.X, origin.Y);
        }

        _marks.Update();
        _marks.SetUnit(1f / _view.Zoom);
        DrawPins();
        DrawPeople();

        var chosen = MapLayer.Marks.GetValueOrDefault(_selected);
        _ring.gameObject.SetActive(chosen != null && !(_dragged == _selected && _moved));
        if (chosen != null)
        {
            var place = _view.ToScreen(chosen.X, chosen.Z);
            _ring.rectTransform.anchoredPosition = new Vector2(place.X, place.Y);
        }

        foreach (var button in Buttons)
        {
            if (button.Key && !(_typing && _keysBox.activeSelf))
                continue;
            var color = button.Chosen?.Invoke() == true ? Chosen : button.Key == _typing && button.Area.Contains(_at) ? Over : Normal;
            if (color == button.Color)
                continue;
            button.Color = color;
            button.Back.color = color;
        }

        SetActive(_typeBox, _typing);
        SetActive(_keysBox, _typing);
        SetActive(_cursor.gameObject, _pad);
        if (_pad)
            _cursor.rectTransform.anchoredPosition = _at;
        if (_typing)
            SetText(_typeText, _typed + (Time.unscaledTime % 1f < 0.5f ? "|" : ""));
        SetText(_count, $"{MapLayer.Marks.Count} of {MarkBook.MostMarks}");
        SetText(_hint, _message != null && Time.unscaledTime < _messageUntil ? _message : Hint());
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

    private static string Hint()
    {
        if (_typing)
            return _pad ? "A letter   Y done   X delete   B cancel" : "Type, then Enter. Esc cancels.";
        var (click, on) = _pad ? ("Press A", "Press A on") : ("Click", "Click");
        var what = _tool switch
        {
            Tool.Move when _selected != 0 => $"Choose a color or symbol for it. {on} it again to write",
            Tool.Move => $"Drag the map or a marking. {on} a marking to change it",
            Tool.Symbol => $"{click} to place the symbol",
            Tool.Text => $"{click} to write. {on} a symbol to name it",
            Tool.Pen => _pad ? "Hold A and draw" : "Hold and draw",
            _ => $"{on} a marking to erase it",
        };
        return _pad
            ? $"{what}.   LB RB: tool   D-pad: symbol, color   LT RT: zoom   X: erase   Y: undo   B: close"
            : $"{what}.   Wheel: zoom   Right button: move   Ctrl+Z: undo   Esc: close";
    }

    /// <summary>The game's own pins: beacons, companions, found places.</summary>
    private static void DrawPins()
    {
        if (Time.unscaledTime >= _nextPins)
        {
            _nextPins = Time.unscaledTime + PinsEvery;
            Pins.Clear();
            Pins.AddRange(MapDevice.Pins(_gps));
            for (var i = 0; i < Pins.Count; i++)
            {
                if (i == PinPictures.Count)
                    PinPictures.Add(MapArt.Symbol(_pinsBox, "pin", MapArt.Plain, Color.white, 0f, 0f, 34f));
                PinPictures[i].texture = Pins[i].Icon;
                PinPictures[i].uvRect = new Rect(0f, 0f, 1f, 1f);
                PinPictures[i].color = Pins[i].Color;
            }

            for (var i = 0; i < PinPictures.Count; i++)
                SetActive(PinPictures[i].gameObject, i < Pins.Count);
        }

        for (var i = 0; i < Pins.Count; i++)
        {
            var place = _view.ToScreen(Pins[i].Position.x, Pins[i].Position.z);
            PinPictures[i].rectTransform.anchoredPosition = new Vector2(place.X, place.Y);
        }
    }

    private static readonly List<MapDevice.Pin> Pins = new();

    /// <summary>Everybody in the game, this player on top and brighter.</summary>
    private static void DrawPeople()
    {
        var count = 0;
        var me = LocalPlayer.Transform;
        foreach (var location in PlayerLocation._players)
        {
            if (location != null && !location.transform.IsChildOf(me) && !me.IsChildOf(location.transform))
                DrawPerson(count++, location.transform, new Color(1f, 0.85f, 0.35f));
        }

        DrawPerson(count++, me, Color.white);
        for (var i = count; i < People.Count; i++)
            SetActive(People[i].gameObject, false);
    }

    private static void DrawPerson(int number, Transform who, Color color)
    {
        if (number == People.Count)
            People.Add(MapArt.Symbol(_pinsBox, "player", Symbols.Find("player"), color, 0f, 0f, 44f));
        var (picture, position) = (People[number], who.position);
        var place = _view.ToScreen(position.x, position.z);
        SetActive(picture.gameObject, true);
        picture.color = color;
        picture.rectTransform.anchoredPosition = new Vector2(place.X, place.Y);
        picture.rectTransform.localRotation = Quaternion.Euler(0f, 0f, -who.eulerAngles.y);
        picture.rectTransform.SetAsLastSibling();
    }

    // ---- tests: they go through the same code as a player's hands ----

    /// <returns>Null for an unknown command.</returns>
    public static string Test(string what, string[] rest)
    {
        if (what is not ("close" or "screen" or "zoom" or "tool" or "pick" or "click" or "drag" or "type" or "key" or "message"))
            return null;
        if (!_open)
            return what == "close" ? "PASS it was closed" : "FAIL the zoomed map is closed";
        switch (what)
        {
            case "close":
                Close();
                return "PASS closed";
            case "screen":
                return $"{(IslandPieces.Count > 0 && _marks.Complete && _marks.Count == MapLayer.Shown.Count ? "PASS" : "FAIL")} {IslandPieces.Count} picture(s) of the island, {_marks.Count} of {MapLayer.Shown.Count} markings, {Pins.Count} of the game's pins, {People.Count(p => p.gameObject.activeSelf)} player(s), "
                    + FormattableString.Invariant($"tool {_tool}, zoom {_view.Zoom:0.0}, middle {_view.X:0} {_view.Z:0}, says \"{_hint.text}\"");
            case "zoom":
                _view.Look(rest.Length > 2 ? MapMarks.Whole(rest[1]) : _view.X, rest.Length > 2 ? MapMarks.Whole(rest[2]) : _view.Z, float.Parse(rest[0], CultureInfo.InvariantCulture));
                return FormattableString.Invariant($"PASS zoom {_view.Zoom:0.0}");
            case "tool":
                return Press($"tool {rest[0]}");
            case "pick":
                var symbol = Press($"symbol {rest[0]}");
                return symbol.StartsWith("PASS") ? Press($"color {rest[1]}") : symbol;
            case "key":
                return Press($"key {string.Join(' ', rest)}");
            case "click":
                return Drag(rest, false);
            case "drag":
                return Drag(rest, true);
            case "type":
                Pretended.Enqueue(new Hands { Cursor = _at, Typed = string.Join(' ', rest) });
                Pretended.Enqueue(new Hands { Cursor = _at, Enter = true });
                return _typing ? "PASS typed" : "FAIL nothing to type into";
            default:
                return $"{(_message != null && _message.Contains(string.Join(' ', rest), StringComparison.OrdinalIgnoreCase) ? "PASS" : "FAIL")} last message: {_message ?? "none"}";
        }
    }

    /// <summary>Puts the cursor onto a button and presses it.</summary>
    private static string Press(string name)
    {
        var button = Buttons.FirstOrDefault(b => b.Name.Equals(name, StringComparison.OrdinalIgnoreCase));
        if (button == null || button.Key != _typing)
            return $"FAIL no button \"{name}\" now";
        Pretended.Enqueue(new Hands { Cursor = button.Area.center, Press = true, Hold = true });
        Pretended.Enqueue(new Hands { Cursor = button.Area.center, Release = true });
        return "PASS pressed";
    }

    private static string Drag(string[] rest, bool far)
    {
        const int steps = 12;
        var from = CursorAt(MapMarks.Whole(rest[0]), MapMarks.Whole(rest[1]));
        var to = far ? CursorAt(MapMarks.Whole(rest[2]), MapMarks.Whole(rest[3])) : from;
        if (!OnMap(from) || !OnMap(to))
            return "FAIL that place is not on the screen: use zoom N X Z first";
        Pretended.Enqueue(new Hands { Cursor = from, Press = true, Hold = true });
        for (var i = 1; far && i <= steps; i++)
            Pretended.Enqueue(new Hands { Cursor = Vector2.Lerp(from, to, i / (float)steps), Hold = true });
        Pretended.Enqueue(new Hands { Cursor = to, Release = true });
        return "PASS done";
    }

    private static Vector2 CursorAt(float x, float z)
    {
        var place = _view.ToScreen(x, z);
        return new Vector2(place.X + MapX, place.Y + MapY);
    }
}
