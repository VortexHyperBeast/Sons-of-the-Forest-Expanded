using Sons.Gui;
using UnityEngine;
using UnityEngine.UI;

namespace ExpandedTestConsole;

/// <summary>Finds and presses the game's own menu buttons by their object name.</summary>
internal static class Menu
{
    private static readonly string[] OpensSaves = { "Continue", "Load", "Slot", "Restore", "Delete" };

    public static Button Find(string name) => Active().FirstOrDefault(b => b.name == name);

    public static bool CanPress(string name)
    {
        var button = Find(name);
        return button != null && button.interactable;
    }

    public static void Press(string name)
    {
        if (OpensSaves.Any(part => name.Contains(part, StringComparison.OrdinalIgnoreCase)))
            throw new CommandFailed($"\"{name}\" leads to saved worlds, it is never pressed");
        var button = Find(name);
        if (button == null)
            throw new CommandFailed($"no button \"{name}\" on the screen. {Describe()}");
        ConsoleLog.Info($"menu: {name}");
        button.onClick.Invoke();
    }

    /// <summary>What is on the screen, so that a failed step can be understood from the log alone.</summary>
    public static string Describe()
    {
        var dialog = Dialog();
        var names = Active().Select(b => b.interactable ? b.name : $"({b.name})").Distinct().Take(40);
        return $"Dialog: {(dialog == null ? "none" : dialog.name)}. Buttons: {string.Join(", ", names)}";
    }

    public static DynamicModalDialogController Dialog()
    {
        var manager = ModalDialogManager._instance;
        var current = manager == null ? null : manager.Current;
        return current != null && current.isActiveAndEnabled ? current : null;
    }

    public static T FindActive<T>() where T : Component =>
        Resources.FindObjectsOfTypeAll<T>().FirstOrDefault(c => c.gameObject.activeInHierarchy);

    private static IEnumerable<Button> Active() =>
        Resources.FindObjectsOfTypeAll<Button>().Where(b => b.isActiveAndEnabled);
}
