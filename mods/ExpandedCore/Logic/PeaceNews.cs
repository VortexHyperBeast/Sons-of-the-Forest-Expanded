using System.Globalization;

namespace ExpandedCore;

/// <summary>One picture on the map for people who stand close together.</summary>
public readonly record struct Crowd(int X, int Z, int Count, bool Hurt);

/// <summary>
/// What the host tells every player about friends, as short texts: found camps, allies near players, guards on their way, and who wears
/// which cloth. The pictures on the map are made from it on each PC, so everybody sees the same.
/// </summary>
public static class PeaceNews
{
    /// <summary>Keeps every text well under the size of one packet.</summary>
    public const int MostCamps = 40, MostCrowds = 12, MostCloths = 24;
    private const int Step = 5;
    private const float Together = 30f;
    // Of MapArt.Colors.
    private const int Red = 1, Green = 4, Blue = 6, White = 0;

    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
    private static bool Read(string text, out int number) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    private static bool OnMap(int x, int z) => Math.Abs((long)x) <= Mark.Edge && Math.Abs((long)z) <= Mark.Edge;
    private static IEnumerable<string[]> Rows(string text) => (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Select(r => r.Split(','));

    // ---- camps ----

    /// <summary>Only friends are ever told, enemies never show.</summary>
    public static string PackCamps(IEnumerable<(float X, float Z, Bond Bond)> camps) => string.Join(';', camps.Where(c => c.Bond >= Bond.Friendly).Take(MostCamps)
        .Select(c => $"{Text((int)MathF.Round(c.X))},{Text((int)MathF.Round(c.Z))},{(c.Bond == Bond.Allied ? 1 : 0)}"));

    public static List<(int X, int Z, bool Allied)> Camps(string text)
    {
        var camps = new List<(int, int, bool)>();
        foreach (var row in Rows(text))
        {
            if (camps.Count < MostCamps && row.Length == 3 && Read(row[0], out var x) && Read(row[1], out var z) && OnMap(x, z))
                camps.Add((x, z, row[2] == "1"));
        }

        return camps;
    }

    // ---- people ----

    /// <summary>In steps of some metres, so that somebody who only turns around is no news.</summary>
    public static List<Crowd> Group(IEnumerable<(float X, float Z, bool Hurt)> people)
    {
        var groups = new List<(float X, float Z, int Count, bool Hurt)>();
        foreach (var (x, z, hurt) in people)
        {
            // Whoever is hurt has a picture of his own: friends have to find him.
            var at = hurt ? -1 : groups.FindIndex(g => !g.Hurt && Tactics.Distance(g.X, g.Z, x, z) < Together);
            if (at < 0)
                groups.Add((x, z, 1, hurt));
            else
                groups[at] = groups[at] with { Count = groups[at].Count + 1 };
        }

        return groups.Take(MostCrowds).Select(g => new Crowd(Rounded(g.X), Rounded(g.Z), g.Count, g.Hurt)).ToList();
    }

    private static int Rounded(float metres) => (int)MathF.Round(metres / Step) * Step;

    public static string PackCrowds(IEnumerable<Crowd> crowds) => string.Join(';', crowds.Take(MostCrowds).Select(c => $"{Text(c.X)},{Text(c.Z)},{Text(c.Count)},{(c.Hurt ? 1 : 0)}"));

    public static List<Crowd> Crowds(string text)
    {
        var crowds = new List<Crowd>();
        foreach (var row in Rows(text))
        {
            if (crowds.Count < MostCrowds && row.Length == 4 && Read(row[0], out var x) && Read(row[1], out var z) && Read(row[2], out var count) && OnMap(x, z) && count is > 0 and < 100)
                crowds.Add(new Crowd(x, z, count, row[3] == "1"));
        }

        return crowds;
    }

    // ---- a camp in need ----

    public static string PackPlace(float x, float z) => $"{Text((int)MathF.Round(x))},{Text((int)MathF.Round(z))}";

    /// <summary>Null when there is none, or when it is damaged.</summary>
    public static (int X, int Z)? Place(string text) =>
        Rows(text).FirstOrDefault() is { Length: 2 } row && Read(row[0], out var x) && Read(row[1], out var z) && OnMap(x, z) ? (x, z) : null;

    // ---- cloth ----

    /// <param name="cloths">The network number of a body, and the tribe for the colour.</param>
    public static string PackCloths(IEnumerable<(string Net, int Tribe)> cloths) => string.Join(';', cloths.Where(c => c.Net != "").OrderBy(c => c.Net, StringComparer.Ordinal).Take(MostCloths).Select(c => $"{c.Net},{Text(c.Tribe)}"));

    public static Dictionary<string, int> Cloths(string text)
    {
        var cloths = new Dictionary<string, int>();
        foreach (var row in Rows(text))
        {
            if (cloths.Count < MostCloths && row.Length == 2 && row[0] != "" && Read(row[1], out var tribe) && tribe is >= 0 and < TribeBook.Most)
                cloths[row[0]] = tribe;
        }

        return cloths;
    }

    // ---- the map ----

    /// <summary>Everything on the map that belongs to the tribes.</summary>
    /// <param name="plea">The place of a camp that asks for help, "" for none.</param>
    /// <param name="bright">Goes on and off: whoever is hurt pulses.</param>
    public static Dictionary<string, Mark> Pictures(string camps, string crowds, string guards, string plea, bool showCamps, bool showAllies, bool showHelp, bool bright)
    {
        var pictures = new Dictionary<string, Mark>();
        if (showCamps)
        {
            foreach (var (x, z, allied) in Camps(camps))
                pictures[$"tribe:camp:{x}:{z}"] = Mark.Symbol(x, z, Shape("camp"), allied ? Green : Blue);
        }

        var number = 0;
        foreach (var crowd in Crowds(crowds))
        {
            number++;
            if (crowd.Hurt ? showHelp : showAllies)
                pictures[$"tribe:ally:{number}"] = Mark.Symbol(crowd.X, crowd.Z, Shape(crowd.Hurt ? "help" : "hand"), crowd.Hurt ? bright ? Red : White : Green, crowd.Count > 1 ? Text(crowd.Count) : "");
        }

        foreach (var crowd in Crowds(guards).Take(showAllies ? 1 : 0))
            pictures["tribe:guards"] = Mark.Symbol(crowd.X, crowd.Z, Shape("horn"), Green);
        if (showHelp && Place(plea) is { } camp)
            pictures["tribe:plea"] = Mark.Symbol(camp.X, camp.Z, Shape("help"), bright ? Red : White, "Camp attacked");
        return pictures;
    }

    private static int Shape(string name) => Symbols.Find(name);
}
