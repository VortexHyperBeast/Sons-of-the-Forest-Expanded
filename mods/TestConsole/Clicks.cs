using System.Reflection;
using System.Runtime.InteropServices;
using HarmonyLib;
using Sons.Input;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace ExpandedTestConsole;

/// <summary>
/// Finds out why a mouse click on a menu button does nothing: writes for each click what was under the mouse,
/// which mode the menu was in, and whether a button got the click.
/// </summary>
internal static class Clicks
{
    private const int WaitFrames = 5;
    private const int LeftButton = 1;

    private sealed class Click
    {
        public string Under;
        public string Selected;
        public string Mode;
        public int DownFrame;
        public int UpFrame = -1;
        public string UnderAtUp;
    }

    private static bool _on;
    private static Click _click;
    private static string _fired;
    private static bool _seen;
    private static int _count;
    private static int _worked;

    public static void Switch(bool on)
    {
        _on = on;
        (_click, _count, _worked) = (null, 0, 0);
        GetAsyncKeyState(LeftButton); // Forgets a press from before.
    }

    public static string Summary() => _count == 0 ? throw new CommandFailed("no clicks seen, use \"clicks on\" first") : $"{_worked} of {_count} clicks reached a button";

    public static void Update()
    {
        var mouse = _on ? Mouse.current : null;
        if (mouse == null)
            return;
        // Windows remembers a press since the last question. The game's input misses scripted clicks that end within one frame.
        var state = GetAsyncKeyState(LeftButton);
        var held = (state & 0x8000) != 0;
        if (_click == null && (held || (state & 1) != 0))
        {
            _seen = false;
            _click = new Click { DownFrame = Time.frameCount, Under = Under(mouse), Selected = Selected(), Mode = Mode() };
        }

        if (_click == null)
        {
            _fired = null;
            return;
        }

        _seen |= mouse.leftButton.wasPressedThisFrame;
        if (_click.UpFrame < 0 && !held)
        {
            _click.UpFrame = Time.frameCount;
            _click.UnderAtUp = Under(mouse);
        }

        if (_click.UpFrame < 0 || Time.frameCount < _click.UpFrame + WaitFrames)
            return;
        _count++;
        if (_fired != null)
            _worked++;
        ConsoleLog.Info($"click {_count}: {(_fired == null ? "NO BUTTON GOT IT" : $"button {_fired}")}; under the mouse {_click.Under} -> {_click.UnderAtUp}; " +
                        $"selected {_click.Selected} -> {Selected()}; {_click.Mode} -> {Mode()}; held {_click.UpFrame - _click.DownFrame} frames, the game's input {(_seen ? "saw" : "did NOT see")} the button go down");
        _click = null;
    }

    [DllImport("user32.dll")]
    private static extern ushort GetAsyncKeyState(int key);

    private static string Under(Mouse mouse)
    {
        var system = EventSystem.current;
        if (system == null)
            return "no event system";
        var pointer = new PointerEventData(system) { position = mouse.position.ReadValue() };
        var hits = new Il2CppSystem.Collections.Generic.List<RaycastResult>();
        system.RaycastAll(pointer, hits);
        if (hits.Count == 0)
            return "nothing";
        var top = hits[0].gameObject;
        var button = top.GetComponentInParent<Button>();
        return button == null ? $"{top.name} (no button)" : $"{button.name}{(button.interactable ? "" : " (off)")}";
    }

    private static string Selected()
    {
        var system = EventSystem.current;
        var selected = system == null ? null : system.currentSelectedGameObject;
        return selected == null ? "nothing" : selected.name;
    }

    private static string Mode()
    {
        var helper = Menu.FindActive<InputGamepadMenuHelper>();
        var systems = Resources.FindObjectsOfTypeAll<EventSystem>().Count(s => s.isActiveAndEnabled);
        var module = EventSystem.current == null ? null : EventSystem.current.currentInputModule;
        return $"[controller mode {(helper == null ? "?" : helper._gamepadActive.ToString())}, cursor {(Cursor.visible ? "shown" : "hidden")} {Cursor.lockState}, " +
               $"window {(Application.isFocused ? "in front" : "NOT in front")}, {systems} event system(s), {(module == null ? "no module" : module.GetIl2CppType().Name)}]";
    }

    [HarmonyPatch]
    internal static class ButtonPatch
    {
        private static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(Button), nameof(Button.OnPointerClick));
            yield return AccessTools.Method(typeof(Button), nameof(Button.OnSubmit));
        }

        private static void Prefix(Button __instance)
        {
            if (_on)
                _fired = __instance.name;
        }
    }
}
