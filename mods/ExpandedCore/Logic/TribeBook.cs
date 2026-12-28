using System.Globalization;
using System.Text;

namespace ExpandedCore;

public readonly record struct Opinion(float Fear, float Hatred)
{
    public Mood Mood => TribeRules.MoodOf(Fear, Hatred);
}

/// <summary>Somebody on the way home when the world was saved.</summary>
public sealed record Messenger(int Id, int Tribe, float SecondsLeft, Dictionary<string, Story> Stories);

/// <summary>
/// The tribes of the island and what each of them thinks of each player. The game only knows villages and small groups,
/// so villages next to each other are one tribe. Kept in the world as text.
/// </summary>
public sealed class TribeBook
{
    public const int Most = 6;
    private const string Format = "1";

    private sealed class Entry
    {
        public float Fear;
        public float Hatred;
        public float Hours;
    }

    private sealed class Tribe
    {
        public string Name;
        public float X;
        public float Z;
        public readonly Dictionary<string, Entry> Opinions = new();
    }

    private readonly List<Tribe> _tribes = new();

    public int Count => _tribes.Count;
    public string NameOf(int tribe) => _tribes[tribe].Name;
    public IReadOnlyList<(float X, float Z)> Centres => _tribes.Select(t => (t.X, t.Z)).ToList();

    /// <summary>The same villages always give the same tribes.</summary>
    public static TribeBook Make(IReadOnlyList<(float X, float Z)> villages)
    {
        var book = new TribeBook();
        var places = villages.OrderBy(v => v.X).ThenBy(v => v.Z).ToList();
        if (places.Count == 0)
            return book;
        // Centres far from each other first, then each moves to the middle of its villages.
        var centres = new List<(float X, float Z)> { places[0] };
        while (centres.Count < Math.Min(Most, places.Distinct().Count()))
            centres.Add(places.OrderByDescending(p => centres.Min(c => Tactics.Distance(p.X, p.Z, c.X, c.Z))).First());
        for (var round = 0; round < 10; round++)
        {
            var groups = places.GroupBy(p => Nearest(centres, p.X, p.Z)).ToDictionary(g => g.Key, g => (g.Average(p => p.X), g.Average(p => p.Z)));
            for (var i = 0; i < centres.Count; i++)
                centres[i] = groups.GetValueOrDefault(i, centres[i]);
        }

        var middle = (X: places.Average(p => p.X), Z: places.Average(p => p.Z));
        var free = new List<(string Name, float X, float Z)>
        {
            ("north", 0f, 1f), ("north-east", 0.7f, 0.7f), ("east", 1f, 0f), ("south-east", 0.7f, -0.7f),
            ("south", 0f, -1f), ("south-west", -0.7f, -0.7f), ("west", -1f, 0f), ("north-west", -0.7f, 0.7f),
        };
        // The furthest out choose their name first.
        foreach (var (x, z) in centres.OrderByDescending(c => Tactics.Distance(c.X, c.Z, middle.X, middle.Z)))
        {
            var best = free.OrderByDescending(f => f.X * (x - middle.X) + f.Z * (z - middle.Z)).First();
            free.Remove(best);
            book._tribes.Add(new Tribe { Name = best.Name, X = x, Z = z });
        }

        return book;
    }

    private static int Nearest(List<(float X, float Z)> centres, float x, float z)
    {
        var best = 0;
        for (var i = 1; i < centres.Count; i++)
        {
            if (Tactics.Distance(x, z, centres[i].X, centres[i].Z) < Tactics.Distance(x, z, centres[best].X, centres[best].Z))
                best = i;
        }

        return best;
    }

    /// <returns>-1 when there are no tribes.</returns>
    public int TribeAt(float x, float z) => _tribes.Count == 0 ? -1 : Nearest(_tribes.Select(t => (t.X, t.Z)).ToList(), x, z);

    /// <param name="hours">Time of the world, stories fade with it.</param>
    public Opinion Of(int tribe, string player, float hours)
    {
        if (tribe < 0 || tribe >= _tribes.Count || !_tribes[tribe].Opinions.TryGetValue(player, out var entry))
            return default;
        return new Opinion(TribeRules.FadeFear(entry.Fear, hours - entry.Hours), TribeRules.FadeHatred(entry.Hatred, hours - entry.Hours));
    }

    /// <summary>What the whole group may expect: the fear of the average player, the hatred for the worst one.</summary>
    public Opinion OfAll(int tribe, IReadOnlyCollection<string> players, float hours)
    {
        if (players.Count == 0)
            return default;
        var all = players.Select(p => Of(tribe, p, hours)).ToList();
        return new Opinion(all.Average(o => o.Fear), all.Max(o => o.Hatred));
    }

    public Opinion Tell(int tribe, string player, Story story, float hours)
    {
        if (tribe < 0 || tribe >= _tribes.Count)
            return default;
        var now = Of(tribe, player, hours);
        return Set(tribe, player, new Opinion(TribeRules.Add(now.Fear, story.Fear), TribeRules.Add(now.Hatred, story.Hatred)), hours);
    }

    public Opinion Set(int tribe, string player, Opinion opinion, float hours)
    {
        _tribes[tribe].Opinions[player] = new Entry { Fear = opinion.Fear, Hatred = opinion.Hatred, Hours = hours };
        return opinion;
    }

    public string Save(IEnumerable<Messenger> onTheWay)
    {
        var text = new StringBuilder(Format);
        foreach (var tribe in _tribes)
        {
            text.Append(Line("T", tribe.Name, tribe.X, tribe.Z));
            foreach (var (player, o) in tribe.Opinions)
                text.Append(Line("O", player, o.Fear, o.Hatred, o.Hours));
        }

        foreach (var m in onTheWay)
        {
            text.Append(Line("M", m.Id, m.Tribe, m.SecondsLeft));
            foreach (var (player, s) in m.Stories)
                text.Append(Line("S", player, s.Kills, s.Cruel, s.AtHome, s.Armour));
        }

        return text.ToString();
    }

    private static string Line(params object[] cells) => "\n" + string.Join("|", cells.Select(c => c is float f ? f.ToString("0.##", CultureInfo.InvariantCulture) : c));

    /// <returns>Null when the text is missing, damaged or from another version: then the tribes begin anew.</returns>
    public static TribeBook Load(string text, out List<Messenger> onTheWay)
    {
        onTheWay = new List<Messenger>();
        var lines = (text ?? "").Split('\n');
        if (lines[0] != Format)
            return null;
        var book = new TribeBook();
        try
        {
            foreach (var cells in lines.Skip(1).Select(l => l.Split('|')))
            {
                float Number(int i) => float.Parse(cells[i], CultureInfo.InvariantCulture) is var n && float.IsFinite(n) ? n : throw new FormatException();
                int Whole(int i) => int.Parse(cells[i], CultureInfo.InvariantCulture);
                switch (cells[0])
                {
                    case "T":
                        book._tribes.Add(new Tribe { Name = cells[1], X = Number(2), Z = Number(3) });
                        break;
                    case "O":
                        book._tribes[^1].Opinions[cells[1]] = new Entry { Fear = Math.Clamp(Number(2), 0f, 100f), Hatred = Math.Clamp(Number(3), 0f, 100f), Hours = Number(4) };
                        break;
                    case "M":
                        onTheWay.Add(new Messenger(Whole(1), Whole(2), Number(3), new Dictionary<string, Story>()));
                        break;
                    case "S":
                        onTheWay[^1].Stories[cells[1]] = new Story { Kills = Whole(2), Cruel = Whole(3), AtHome = Whole(4), Armour = Number(5) };
                        break;
                }
            }
        }
        catch (Exception e) when (e is FormatException or OverflowException or IndexOutOfRangeException or ArgumentOutOfRangeException)
        {
            onTheWay.Clear();
            return null;
        }

        return book.Count == 0 ? null : book;
    }
}
