using UnityEngine;
using TheForest.Utils;

namespace ExpandedMenus;

/// <summary>Answers the test console: "PASS ...", "FAIL ..." or "INFO ...".</summary>
internal static class Check
{
    public static string Run(string line)
    {
        var words = (line ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var rest = string.Join(' ', words.Skip(1));
        switch (words.FirstOrDefault())
        {
            case "status":
                return $"INFO storm {(StormView.On ? "on" : "off")}, {StormView.Shown} pictures, {StormView.Cost:0.0} ms, sound {StormView.SoundState}, menu {Title.State}, character {Looks.Clean(Config.Character.Value)}, in the world {Characters.State}, {Core.Errors} errors";
            case "errors":
                return Core.Errors == 0 ? "PASS no errors in the menus" : $"FAIL {Core.Errors} errors, see UserData/ExpandedMenus/menus.log";
            case "storm":
                if (rest is "on" or "off")
                {
                    Config.StormEntry.Value = rest == "on";
                    return $"INFO storm {rest}";
                }
                return StormView.On && StormView.Shown > 0 ? $"PASS the storm is shown, {StormView.Shown} pictures, {StormView.Cost:0.0} ms each" : "FAIL the storm is not shown";
            case "title":
                return Title.State.StartsWith("shows") ? $"PASS the menu {Title.State}" : $"FAIL the menu {Title.State}";
            case "press":
                return Title.PressLine(rest) ? $"PASS pressed {rest}" : $"FAIL no line \"{rest}\", the menu {Title.State}";
            case "character":
                if (rest == "")
                    return $"INFO {Looks.Clean(Config.Character.Value)}";
                if (!Looks.All.Contains(rest, StringComparer.OrdinalIgnoreCase))
                    return $"FAIL one of: {string.Join(", ", Looks.All)}";
                Config.ChooseCharacter(rest);
                return $"PASS character {Config.Character.Value}, counts from the next world";
            case "look":
                if (!LocalPlayer.IsInWorld || LocalPlayer.RaceSystem == null)
                    return "FAIL not in a world";
                var has = Looks.Name((int)LocalPlayer.RaceSystem.CurrentRace);
                return string.Equals(has, rest, StringComparison.OrdinalIgnoreCase) ? $"PASS this player is {has}" : $"FAIL this player is {has}, not {rest}";
            case "bar":
                return PauseBar.Visible ? "PASS the pause bar is shown" : "FAIL the pause bar is not shown";
            default:
                return "FAIL menus status, errors, storm [on|off], title, press X, character [X], look X or bar";
        }
    }
}
