namespace ExpandedCore;

/// <summary>
/// Everything the mod shows on the GPS and on the zoomed map. The markings of the players are in here, and any other feature
/// can add its own: Show("tribe:3", mark) and Hide("tribe:3") on every PC that should see it. Players can only change
/// what has a number of its own, which is the markings.
/// </summary>
internal static class MapLayer
{
    private static readonly Dictionary<string, Mark> All = new();
    private static readonly Dictionary<int, Mark> Markings = new();

    public static IReadOnlyDictionary<string, Mark> Shown => All;

    /// <summary>The markings of the players by their number, the same on every PC.</summary>
    public static IReadOnlyDictionary<int, Mark> Marks => Markings;

    /// <summary>Goes up with every change.</summary>
    public static int Version { get; private set; }

    public static void Show(string key, Mark mark)
    {
        All[key] = mark;
        Version++;
    }

    public static void Hide(string key)
    {
        if (All.Remove(key))
            Version++;
    }

    public static string KeyOf(int id) => $"mark:{id}";

    /// <param name="mark">Null: erased.</param>
    internal static void SetMark(int id, Mark mark)
    {
        if (mark == null)
        {
            Markings.Remove(id);
            Hide(KeyOf(id));
            return;
        }

        Markings[id] = mark;
        Show(KeyOf(id), mark);
    }

    internal static void ClearMarks()
    {
        foreach (var id in Markings.Keys.ToList())
            SetMark(id, null);
    }
}
