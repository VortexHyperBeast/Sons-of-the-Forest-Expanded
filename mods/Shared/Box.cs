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

    public static void Show(string title, string message)
    {
        _open = GenericModalDialog.ShowDialog(title, message);
        _closing = false;
    }

    /// <summary>Call every frame.</summary>
    public static void Update()
    {
        if (_open is null)
            return;
        if (_open == null || !_open.isActiveAndEnabled)
        {
            _open = null;
            return;
        }

        if (_closing)
        {
            // The box did not take the button itself.
            GenericModalDialog.Close();
            _open = null;
            return;
        }

        // While the selection is in the box, a button of the gamepad does not press the menu behind it.
        var events = EventSystem.current;
        var button = _open.GetComponentsInChildren<Button>().FirstOrDefault(b => b.isActiveAndEnabled);
        if (events != null && button != null && events.currentSelectedGameObject != button.gameObject)
            events.SetSelectedGameObject(button.gameObject);
        var pad = Gamepad.current;
        _closing = pad != null && (pad.buttonSouth.wasPressedThisFrame || pad.buttonEast.wasPressedThisFrame);
    }
}
