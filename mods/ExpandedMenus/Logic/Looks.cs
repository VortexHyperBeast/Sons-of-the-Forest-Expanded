namespace ExpandedMenus;

/// <summary>The characters to choose from. The names are the game's own, its numbers are their places in the list.</summary>
public static class Looks
{
    /// <summary>No choice: as in the game, by chance or as it was saved.</summary>
    public const string Any = "As in the game";

    /// <summary>In the order of the game's own list (PlayerRace.Race).</summary>
    private static readonly string[] ByNumber = { "White 1", "Black 1", "Latin 1", "Asian", "Black 2", "White 2", "Black 3", "Latin 2" };

    /// <summary>In the order of the menu.</summary>
    public static readonly string[] All = new[] { Any }.Concat(ByNumber.OrderBy(n => n, StringComparer.Ordinal)).ToArray();

    /// <summary>The game's number of a character, null when the game is to choose. Something unknown in the file counts as no choice.</summary>
    public static int? Number(string name)
    {
        var at = Array.FindIndex(ByNumber, n => string.Equals(n, name?.Trim(), StringComparison.OrdinalIgnoreCase));
        return at < 0 ? null : at;
    }

    public static string Name(int number) => number >= 0 && number < ByNumber.Length ? ByNumber[number] : $"unknown ({number})";

    /// <summary>The name as it is written in the list, "As in the game" for something unknown.</summary>
    public static string Clean(string name) => Number(name) is { } number ? ByNumber[number] : Any;
}
