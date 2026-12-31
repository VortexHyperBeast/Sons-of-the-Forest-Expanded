using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ExpandedMenus;

/// <summary>The line "CHARACTER" of the main menu and the list behind it. It is only here, so before a game is started or joined.</summary>
public static partial class Title
{
    private const string CharacterPage = "character";
    private static bool _choosing, _dragging, _padLast;
    private static TextMeshProUGUI _hint;
    private static string _hintFor;

    /// <summary>What the menu shows, for the check of the test console.</summary>
    internal static string State => !_built ? "is not up" : !_show ? "is behind another page" : $"shows {string.Join(", ", Lines.Select(l => l.T.text))}";

    /// <summary>The camera and the lights of the title scene were found and changed.</summary>
    internal static bool CaveLit => _cam && Lights.Count > 0;

    internal static bool PressLine(string label)
    {
        if (!_built || !_show)
            return false;
        var at = Lines.FindIndex(l => string.Equals(l.T.text, label, StringComparison.OrdinalIgnoreCase));
        if (at >= 0)
            Press(at);
        return at >= 0;
    }

    /// <summary>Moves the choice to a line without pressing it, as the mouse does.</summary>
    internal static bool PointLine(string label)
    {
        var at = _built && _show ? Lines.FindIndex(l => string.Equals(l.T.text, label, StringComparison.OrdinalIgnoreCase)) : -1;
        if (at < 0)
            return false;
        _sel = at;
        _moving = true;
        return true;
    }

    /// <summary>Whoever the chosen line names stands next to the list. On BACK the last one stays.</summary>
    private static void ShowFace()
    {
        try
        {
            var open = _show && _set == CharacterPage;
            if (!open)
                Face.Want(null);
            else if (_sel < Looks.All.Length)
                Face.Want(Looks.Number(Looks.All[_sel]));
            if (open)
                TurnFace(Time.unscaledDeltaTime);
            else
                _dragging = false;
            if (!open && Face.Seen <= 0)
                Face.Turn.Reset();
            Face.Update(Time.unscaledTime, Time.unscaledDeltaTime);
            Hint(open ? Face.Seen : 0);
        }
        catch (Exception e)
        {
            Core.Err(e);
        }
    }

    /// <summary>The mouse takes hold of him anywhere beside the list; on a gamepad the right stick turns him, on the keyboard left and right.</summary>
    private static void TurnFace(float dt)
    {
        if (!Application.isFocused)
        {
            _dragging = false;
            return;
        }

        if (Mouse.current is { } mouse)
        {
            var at = mouse.position.ReadValue();
            if (mouse.leftButton.wasPressedThisFrame)
                _dragging = Face.Seen > 0 && !OverLine(at);
            else if (!mouse.leftButton.isPressed)
                _dragging = false;
            var way = mouse.delta.ReadValue();
            if (way.sqrMagnitude > 1)
                _padLast = false;
            if (_dragging)
            {
                Face.Turn.Hold();
                if (way.x != 0 && Screen.height > 0)
                    Face.Turn.Drag(way.x / Screen.height);
            }
        }

        if (Keyboard.current is { } keys)
        {
            var x = (keys.rightArrowKey.isPressed || keys.dKey.isPressed ? 1 : 0) - (keys.leftArrowKey.isPressed || keys.aKey.isPressed ? 1 : 0);
            Face.Turn.Stick(x, dt);
        }

        if (Gamepad.current is { } pad)
        {
            var stick = pad.rightStick.ReadValue();
            Face.Turn.Stick(stick.x, dt);
            if (stick.sqrMagnitude > 0.1f || pad.leftStick.ReadValue().sqrMagnitude > 0.1f || pad.dpad.ReadValue().sqrMagnitude > 0.1f || pad.buttonSouth.isPressed)
                _padLast = true;
        }
    }

    private static bool OverLine(Vector2 at) => Lines.Any(l => RectTransformUtility.RectangleContainsScreenPoint(l.Rt, at, null));

    /// <summary>One small line under him that says how to turn him, as quiet as the version in the corner.</summary>
    private static void Hint(float seen)
    {
        if (seen <= 0)
        {
            if (_hint && _hint.enabled)
                _hint.enabled = false;
            return;
        }

        if (!_hint)
        {
            if (!_root)
                return;
            _hint = Text(_root.transform, 15, 1.5f);
            _hint.font = _footer.font;
            _hint.alignment = TextAlignmentOptions.Bottom;
            _hint.rectTransform.pivot = new Vector2(0.5f, 0);
            _hint.rectTransform.sizeDelta = new Vector2(Width, 24);
            _hintFor = null;
        }

        var text = _padLast ? "Right stick: turn" : "Drag to turn";
        if (_hintFor != text)
            _hint.text = _hintFor = text;
        _hint.rectTransform.anchorMin = _hint.rectTransform.anchorMax = new Vector2(Face.Across, 0);
        _hint.rectTransform.anchoredPosition = new Vector2(0, 60);
        _hint.color = new Color(1, 1, 1, 0.38f * seen);
        _hint.enabled = true;
    }

    private static void CharacterLine() => Add("CHARACTER", Looks.Clean(Config.Character.Value), () => _choosing = true);

    private static void CharacterLines()
    {
        foreach (var name in Looks.All)
            Add(name.ToUpperInvariant(), null, () =>
            {
                Config.ChooseCharacter(name);
                _choosing = false;
            });
    }
}
