using System.Globalization;

namespace ExpandedCore;

/// <summary>What is happening right now, as the host knows it.</summary>
public sealed class EventRun
{
    public Happening What;
    /// <summary>Goes up with each one, so that the same one is told only once.</summary>
    public int Number;
    public float X, Z;
    /// <summary>Who asks, who comes or who wants the crate, -1 for nobody known.</summary>
    public int Tribe = -1;
    /// <summary>Hours for supplies and wishes, seconds for a siege.</summary>
    public float Left;
    public int Waves;
    /// <summary>A player came close: enemies are there, and the map shows the right place.</summary>
    public bool Found;
    public List<int> Enemies = new();
    public List<Loot> Needs = new();

    public string Save() => string.Join("|", string.Create(CultureInfo.InvariantCulture, $"{(int)What}|{Number}|{X:0.#}|{Z:0.#}|{Tribe}|{Left:0.##}|{Waves}|{(Found ? 1 : 0)}"), string.Join(",", Enemies), EventLoot.Pack(Needs));

    /// <summary>Null when it is damaged.</summary>
    public static EventRun Read(string text)
    {
        var cells = (text ?? "").Split('|');
        var run = new EventRun();
        if (cells.Length != 10 || !EventBook.Whole(cells[0], out var what) || what is < 1 or > 3 || !EventBook.Whole(cells[1], out run.Number) || !EventBook.Number(cells[2], out run.X) || !EventBook.Number(cells[3], out run.Z)
            || !EventBook.Whole(cells[4], out run.Tribe) || !EventBook.Number(cells[5], out run.Left) || !EventBook.Whole(cells[6], out run.Waves))
            return null;
        run.What = (Happening)what;
        run.Found = cells[7] == "1";
        foreach (var id in cells[8].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (run.Enemies.Count < EventRules.MostAlive && EventBook.Whole(id, out var number))
                run.Enemies.Add(number);
        }

        run.Needs = EventLoot.Read(cells[9]);
        return run.What == Happening.Wish && run.Needs.Count == 0 ? null : run;
    }
}

/// <summary>What is kept in the world about events: when the next one comes, and what is happening.</summary>
public sealed class EventBook
{
    /// <summary>Hour of the world, below 0 before the first look.</summary>
    public float Due = -1f;
    public Happening Last, Chosen;
    public float ChosenAt;
    public int Count;
    public EventRun Run;

    public string Save() => string.Create(CultureInfo.InvariantCulture, $"1|{Due:0.##}|{(int)Last}|{(int)Chosen}|{ChosenAt:0.##}|{Count}") + (Run == null ? "" : "\n" + Run.Save());

    /// <summary>Nothing or nonsense: a new one.</summary>
    public static EventBook Load(string text)
    {
        var lines = (text ?? "").Split('\n', 2);
        var cells = lines[0].Split('|');
        var book = new EventBook();
        if (cells.Length != 6 || cells[0] != "1" || !Number(cells[1], out book.Due) || !Whole(cells[2], out var last) || !Whole(cells[3], out var chosen) || !Number(cells[4], out book.ChosenAt) || !Whole(cells[5], out book.Count))
            return new EventBook();
        book.Last = last is >= 0 and <= 3 ? (Happening)last : Happening.None;
        book.Chosen = chosen is >= 0 and <= 3 ? (Happening)chosen : Happening.None;
        book.Run = lines.Length > 1 ? EventRun.Read(lines[1]) : null;
        return book;
    }

    internal static bool Whole(string text, out int number) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    internal static bool Number(string text, out float number) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);
}

/// <summary>What every player is told of an event that goes on. Whoever joins later gets it too.</summary>
/// <param name="Found">False: the place is only roughly right.</param>
/// <param name="Tribe">The name of its area, "" for none.</param>
/// <param name="Needs">What is still missing for a wish.</param>
public sealed record EventNews(int Number, Happening What, int X, int Z, bool Found, string Tribe, int Waves, IReadOnlyList<Loot> Needs)
{
    // Of MapArt.Colors.
    private const int Red = 1, Orange = 2, Yellow = 3;

    public static string Pack(EventRun run, string tribe)
    {
        var (x, z) = run.What == Happening.Supplies && !run.Found ? EventRules.Area(run.X, run.Z, run.Number) : (run.X, run.Z);
        return string.Create(CultureInfo.InvariantCulture, $"{run.Number}|{(int)run.What}|{(int)MathF.Round(x)}|{(int)MathF.Round(z)}|{(run.Found || run.What != Happening.Supplies ? 1 : 0)}|{run.Waves}|{EventLoot.Pack(run.Needs)}|{Mark.Clean(tribe)}");
    }

    /// <summary>Null when nothing happens, or when it is damaged.</summary>
    public static EventNews Read(string text)
    {
        var cells = (text ?? "").Split('|', 8);
        if (cells.Length != 8 || !EventBook.Whole(cells[0], out var number) || !EventBook.Whole(cells[1], out var what) || what is < 1 or > 3 || !EventBook.Whole(cells[2], out var x) || !EventBook.Whole(cells[3], out var z)
            || Math.Abs((long)x) > Mark.Edge || Math.Abs((long)z) > Mark.Edge || !EventBook.Whole(cells[5], out var waves))
            return null;
        return new EventNews(number, (Happening)what, x, z, cells[4] == "1", Mark.Clean(cells[7]), waves, EventLoot.Read(cells[6]));
    }

    public bool HasCrate => Found && What is Happening.Supplies or Happening.Wish;

    private string Who => Tribe == "" ? "A tribe" : $"The tribe in the {Tribe}";

    public Mark Picture() => What switch
    {
        Happening.Supplies => Mark.Symbol(X, Z, Symbols.Find("chest"), Orange, Found ? "Supplies" : "Supplies near here"),
        Happening.Wish => Mark.Symbol(X, Z, Symbols.Find("question"), Yellow, "A tribe's wish"),
        _ => Mark.Symbol(X, Z, Symbols.Find("danger"), Red, "Night siege"),
    };

    /// <summary>The one message when it begins, for this player.</summary>
    /// <param name="onMap">The picture is on this player's map.</param>
    public string Begins(float meX, float meZ, bool onMap, Func<int, string> nameOf)
    {
        var where = Bearing.Words(meX, meZ, X, Z);
        return What switch
        {
            Happening.Supplies => $"Lost supplies lie somewhere around {where}. Others want them too, in a day they are gone." + (onMap ? " The chest on your map shows the area." : ""),
            Happening.Wish => $"{Who} asks you for {EventLoot.Words(Needs, nameOf)}. Bring it to the crate in their camp, {where}, within two days." + (onMap ? " It is the question mark on your map." : ""),
            _ => Waves > 0 ? $"{Who} storms a base, {where}!" : $"{Who} will storm your base tonight! You have {EventRules.Prepares / 60f:0} minutes to get ready.",
        };
    }

    /// <summary>What a wish still needs.</summary>
    public string Missing(Func<int, string> nameOf) => $"Still missing: {EventLoot.Words(Needs, nameOf)}.";
}
