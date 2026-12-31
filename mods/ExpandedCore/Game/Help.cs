using SonsSdk;
using RedLoader;
using RedLoader.Preferences;
using UnityEngine.InputSystem;

namespace ExpandedCore;

/// <summary>
/// What the help page needs to know: which features are on, for the host too, and which keys are set. The page itself is drawn by Expanded Menus,
/// a mod of its own; the two only know each other by the names below.
/// </summary>
internal static class Help
{
    private const string OffName = "help-off";
    private const string RowsForMenus = "ExpandedCore.help", PageOfMenus = "ExpandedMenus.help";

    public static void Init()
    {
        AppDomain.CurrentDomain.SetData(RowsForMenus, (Func<List<string[]>>)Rows);
        Settings.HelpKey.Notify(FromKey);
    }

    private static void FromKey()
    {
        if (AppDomain.CurrentDomain.GetData(PageOfMenus) is Func<string, string> page)
            page("key");
    }

    /// <summary>On the host, now and then: what guests have to leave out.</summary>
    public static void Publish(SharedState state) => state.Set(OffName, HelpBook.OffHere(Has, CoreMod.Parts.Runs));

    private static List<string[]> Rows() => HelpBook.Rows(HelpBook.Shown(Has, CoreMod.Parts.Runs, Session.State.Get(OffName), BoltNetwork.isClient), ButtonsOf);

    private static (string Key, string Pad) ButtonsOf(Control control) =>
        (Controls.Text(control, false, KeyOf, ActionOf), Controls.Text(control, true, KeyOf, ActionOf));

    private static string KeyOf(string setting) => Settings.Category.GetEntry(setting) is KeybindConfigEntry key && !string.IsNullOrEmpty(key.Value) ? key.FullPath : null;

    private static string ActionOf(string name, bool pad)
    {
        try
        {
            InputAction action = Sons.Input.InputSystem.GetInputActionFromName($"default/{name}");
            if (action == null)
                return null;
            var bindings = action.bindings;
            for (var i = 0; i < bindings.Count; i++)
            {
                var path = bindings[i].effectivePath ?? "";
                if (pad ? path.StartsWith("<Gamepad>") : path.StartsWith("<Keyboard>") || path.StartsWith("<Mouse>"))
                    return Controls.NameOf(path);
            }
        }
        catch (Exception e)
        {
            CoreLog.Fail($"help: button of {name}: {e.Message}");
        }

        return null;
    }

    /// <summary>Whether a setting changes anything compared with the game.</summary>
    private static bool Has(string setting)
    {
        switch (setting)
        {
            case "deaths_tools":
                return Settings.Deaths.Value == nameof(DeathLoss.KeepTools);
            case "deaths_all":
                return Settings.Deaths.Value == nameof(DeathLoss.KeepEverything);
            case "items":
                return Enumerable.Range(0, ItemLimitRules.Kinds.Length).Any(kind => ItemLimitRules.Factor(Settings.ItemLimit(kind).Value) > 1f);
            default:
                return HelpBook.IsOn(Settings.Category.GetEntry(setting)?.BoxedValue);
        }
    }

    /// <summary>For tests: "help", "help has goggles", "help open", "help close", "help group 3", "help shown".</summary>
    public static string Test(string text)
    {
        var words = text.Split(' ', 2, StringSplitOptions.RemoveEmptyEntries);
        var rows = Rows();
        switch (words.FirstOrDefault())
        {
            case null:
                foreach (var row in rows)
                    CoreLog.Info($"help: {string.Join(" | ", row)}");
                return $"{(rows.Count(r => r[0] == "group") > 1 ? "PASS" : "FAIL")} {rows.Count(r => r[0] == "entry")} features, {rows.Count(r => r[0] == "button")} buttons, all in core.log";
            case "has" or "hasnot" when words.Length == 2:
                var there = rows.Any(r => r[0] == "entry" && r[1].Contains(words[1], StringComparison.OrdinalIgnoreCase));
                return $"{(there == (words[0] == "has") ? "PASS" : "FAIL")} \"{words[1]}\" is {(there ? "" : "not ")}on the page";
            default:
                return AppDomain.CurrentDomain.GetData(PageOfMenus) is Func<string, string> page ? page(text) : "FAIL Expanded Menus is not there";
        }
    }
}
