using UnityEngine;
namespace ExpandedMenus;

/// <summary>The line "CHARACTER" of the main menu and the list behind it. It is only here, so before a game is started or joined.</summary>
public static partial class Title
{
    private const string CharacterPage = "character";
    private static bool _choosing;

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
            if (!_show || _set != CharacterPage)
                Face.Want(null);
            else if (_sel < Looks.All.Length)
                Face.Want(Looks.Number(Looks.All[_sel]));
            Face.Update(Time.unscaledTime, Time.unscaledDeltaTime);
        }
        catch (Exception e)
        {
            Core.Err(e);
        }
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
