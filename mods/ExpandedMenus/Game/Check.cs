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
                return $"INFO background {(Title.CaveLit ? "red cave" : "of the game")}, menu {Title.State}, character {Looks.Clean(Config.Character.Value)}, in the world {Characters.State}, {Core.Errors} errors";
            case "errors":
                return Core.Errors == 0 ? "PASS no errors in the menus" : $"FAIL {Core.Errors} errors, see UserData/ExpandedMenus/menus.log";
            case "cave":
                return Title.CaveLit ? "PASS the cave is in red light" : "FAIL the cave is as in the game";
            case "title":
                return Title.State.StartsWith("shows") ? $"PASS the menu {Title.State}" : $"FAIL the menu {Title.State}";
            case "press":
                return Title.PressLine(rest) ? $"PASS pressed {rest}" : $"FAIL no line \"{rest}\", the menu {Title.State}";
            case "point":
                return Title.PointLine(rest) ? $"PASS the choice is on {rest}" : $"FAIL no line \"{rest}\", the menu {Title.State}";
            case "face":
                return Face.Check(rest);
            case "turn":
                if (!float.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var degrees))
                    return "FAIL menus turn 150";
                Face.Turn.By(degrees);
                return $"PASS turned by {degrees:0} degrees";
            case "side":
                return rest is "front" or "back" ? Face.Side(rest) : "FAIL menus side front or back";
            case "light":
                return float.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var times) ? Face.Brightness(times) : "FAIL menus light 1.5";
            case "gloss":
                return float.TryParse(rest, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out var glint) ? Face.Gloss(glint) : "FAIL menus gloss 1";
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
                return "FAIL menus status, errors, cave, title, press X, point X, face X (or nobody), turn X, side front (or back), light X, gloss X, character [X], look X or bar";
        }
    }
}
