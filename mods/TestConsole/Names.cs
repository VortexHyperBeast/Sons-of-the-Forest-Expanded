namespace ExpandedTestConsole;

/// <summary>Finds an item or character by what a person would type: "modern axe" is ModernAxe.</summary>
public static class Names
{
    private const int MaxShown = 15;

    /// <summary>The one that has this name, or else the only one with the text in its name. Fails with suggestions.</summary>
    public static T Find<T>(string text, IEnumerable<T> all, Func<T, string> nameOf, string what)
    {
        var items = all.ToList();
        var wanted = Plain(text);
        if (wanted.Length > 0)
        {
            var exact = items.Where(i => Plain(nameOf(i)) == wanted).ToList();
            if (exact.Count > 0)
                return exact[0];
            var partly = items.Where(i => Plain(nameOf(i)).Contains(wanted)).ToList();
            if (partly.Count == 1)
                return partly[0];
            if (partly.Count > 1)
                throw new CommandFailed($"\"{text}\" fits {partly.Count} {what}s: {Show(partly, nameOf)}");
        }

        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(Plain).Where(w => w.Length > 2).ToList();
        var close = items.Where(i => words.Any(Plain(nameOf(i)).Contains)).ToList();
        throw new CommandFailed($"no {what} \"{text}\"" + (close.Count == 0 ? "" : $", close: {Show(close, nameOf)}"));
    }

    /// <summary>Only small letters and digits.</summary>
    public static string Plain(string name) => string.Concat((name ?? "").Where(char.IsLetterOrDigit)).ToLowerInvariant();

    private static string Show<T>(IEnumerable<T> items, Func<T, string> nameOf) => string.Join(", ", items.Take(MaxShown).Select(nameOf));
}
