using SonsSdk;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace SotfExpanded.Shared;

/// <summary>
/// A message box that also closes with a gamepad. RedLoader's box can only be clicked: it never gets the selection.
/// </summary>
internal static class Box
{
    private static GenericModalDialog _open;
    private static bool _closing;
    private static bool _choice;
    private static int _chosen;
    private static Action _next;

    public static void Show(string title, string message)
    {
        _open = GenericModalDialog.ShowDialog(title, message);
        _closing = _choice = false;
        _next = null;
    }

    /// <summary>With up to three buttons besides "Cancel". What they do comes one frame later, when the box is closed, so it may open the next one.</summary>
    public static void Ask(string title, string message, IReadOnlyList<(string Text, Action Do)> choices)
    {
        Show(title, message);
        _choice = true;
        _chosen = 0;
        for (var i = 0; i < choices.Count; i++)
        {
            var act = choices[i].Do;
            Action set = () => _next = act;
            if (i == 0)
                _open.SetOption1(choices[i].Text, set);
            else if (i == 1)
                _open.SetOption2(choices[i].Text, set);
            else if (i == 2)
                _open.SetOption3(choices[i].Text, set);
        }
    }

    /// <summary>Call every frame.</summary>
    public static void Update()
    {
        if (_open is null)
            return;
        if (_open == null || !_open.isActiveAndEnabled)
        {
            _open = null;
            var next = _next;
            _next = null;
            next?.Invoke();
            return;
        }

        if (_closing)
        {
            // The box did not take the button itself.
            GenericModalDialog.Close();
            return;
        }

        // While the selection is in the box, a button of the gamepad does not press the menu behind it.
        var events = EventSystem.current;
        var buttons = _open.GetComponentsInChildren<Button>().Where(b => b.isActiveAndEnabled).ToList();
        var pad = Gamepad.current;
        if (buttons.Count > 0)
        {
            if (_choice && pad != null)
                _chosen += (pad.dpad.right.wasPressedThisFrame || pad.dpad.down.wasPressedThisFrame ? 1 : 0) - (pad.dpad.left.wasPressedThisFrame || pad.dpad.up.wasPressedThisFrame ? 1 : 0);
            _chosen = Math.Clamp(_chosen, 0, buttons.Count - 1);
            var button = buttons[_choice ? _chosen : 0];
            if (events != null && events.currentSelectedGameObject != button.gameObject)
                events.SetSelectedGameObject(button.gameObject);
            if (_choice && pad != null && pad.buttonSouth.wasPressedThisFrame)
            {
                // Closed right after it, so that the button does not count twice when the box takes it itself.
                if (_next == null)
                    button.onClick.Invoke();
                _closing = true;
                return;
            }
        }

        _closing = pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame);
    }
}
