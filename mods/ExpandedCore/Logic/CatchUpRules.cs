namespace ExpandedCore;

/// <summary>What somebody gets who joins a world for the first time when the others have played it for days.</summary>
public static class CatchUpRules
{
    public const int FromDay = 3;
    private const int NewStrength = 3;

    /// <summary>By the game's numbers of the items. Nothing that exists only once, no guns and no ammunition.</summary>
    private static readonly (int Day, int Item, int Count)[] Gifts =
    {
        (3, 437, 2), // Pills
        (3, 441, 3), // Energy bar
        (3, 434, 2), // Canned food
        (3, 403, 2), // Rope
        (3, 415, 4), // Cloth
        (3, 419, 2), // Duct tape
        (3, 392, 10), // Stick
        (3, 519, 4), // Hide armour
        (10, 455, 2), // Health mix
        (10, 494, 4), // Bone armour
        (10, 418, 2), // Wire
        (10, 527, 2), // Batteries
        (10, 502, 10), // Coins
        (25, 456, 2), // Health mix plus
        (25, 416, 2), // Circuit board
        (25, 494, 4), // Bone armour
    };

    public static IReadOnlyList<Things> Kit(int day) =>
        Gifts.Where(t => t.Day <= day).GroupBy(t => t.Item).Select(g => new Things(g.Key, g.Sum(t => t.Count))).ToList();

    /// <summary>Halfway to the host, never down.</summary>
    public static int Strength(int own, int host) => Math.Max(own, host / 2);

    /// <summary>Somebody who has played this world before the mod came is not new.</summary>
    /// <param name="found">Weapons and tools that have to be found first.</param>
    public static bool IsNew(int strength, int found) => strength <= NewStrength && found == 0;

    // ---- the places on the map ----

    /// <summary>Which places are found, as a short text: one letter for four places. Every PC has the same list of places.</summary>
    public static string Pack(IReadOnlyList<bool> found)
    {
        var letters = new char[(found.Count + 3) / 4];
        for (var i = 0; i < letters.Length; i++)
        {
            var part = 0;
            for (var bit = 0; bit < 4 && i * 4 + bit < found.Count; bit++)
                part |= found[i * 4 + bit] ? 1 << bit : 0;
            letters[i] = "0123456789abcdef"[part];
        }

        return new string(letters);
    }

    /// <summary>What is found in either of two such texts. For a server that does not know the places itself.</summary>
    /// <returns>The new one alone when nothing was known or the game's list has another length now; null when it is no such text.</returns>
    public static string Join(string known, string fresh)
    {
        if (string.IsNullOrEmpty(fresh) || fresh.Length > 500 || Unpack(fresh, fresh.Length * 4) is not { } found)
            return null;
        if (Unpack(known, found.Length) is not { } before)
            return fresh;
        return Pack(found.Zip(before, (a, b) => a || b).ToList());
    }

    /// <returns>Null when it does not fit to this number of places.</returns>
    public static bool[] Unpack(string text, int count)
    {
        if (text == null || text.Length != (count + 3) / 4 || !text.All(c => c is (>= '0' and <= '9') or (>= 'a' and <= 'f')))
            return null;
        var found = new bool[count];
        for (var i = 0; i < count; i++)
            found[i] = (Convert.ToInt32(text[i / 4].ToString(), 16) & (1 << (i % 4))) != 0;
        return found;
    }
}
