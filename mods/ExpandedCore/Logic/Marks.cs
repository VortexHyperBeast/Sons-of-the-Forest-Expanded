using System.Globalization;
using System.Text;

namespace ExpandedCore;

public enum MarkKind
{
    Symbol,
    Text,
    Line,
}

/// <summary>
/// Something a player put on the map. Places are whole meters in the world. A symbol may have a text under it,
/// a line has its points instead of a shape. Written as one short line of text, for the save and for the network.
/// </summary>
public sealed record Mark(MarkKind Kind, int X, int Z, int Shape, int Color, string Text, string Points)
{
    public const int LongestText = 32;
    public const int MostPoints = 40;
    public const int Colors = 9;

    /// <summary>The island is about 4 km wide, with some sea around it.</summary>
    public const int Edge = 2500;

    private const char Between = ';';
    private const int Fields = 7;

    public static Mark Symbol(int x, int z, int shape, int color, string text = "") => new(MarkKind.Symbol, x, z, shape, color, Clean(text), "");

    public static Mark Words(int x, int z, int color, string text) => new(MarkKind.Text, x, z, 0, color, Clean(text), "");

    public static Mark Line(IReadOnlyList<(int X, int Z)> points, int color)
    {
        var from = points[0];
        return new Mark(MarkKind.Line, from.X, from.Z, 0, color, "",
            string.Join(' ', points.Skip(1).Select(p => FormattableString.Invariant($"{p.X - from.X},{p.Z - from.Z}"))));
    }

    /// <summary>All points of a line, in the world.</summary>
    public IEnumerable<(int X, int Z)> Path()
    {
        yield return (X, Z);
        foreach (var point in Points.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var comma = point.IndexOf(',');
            yield return (X + Number(point[..comma]), Z + Number(point[(comma + 1)..]));
        }
    }

    public Mark MovedTo(int x, int z) => this with { X = x, Z = z };

    // The text is last: it may hold everything.
    public override string ToString() => string.Join(Between, ((int)Kind).ToString(CultureInfo.InvariantCulture),
        X.ToString(CultureInfo.InvariantCulture), Z.ToString(CultureInfo.InvariantCulture),
        Shape.ToString(CultureInfo.InvariantCulture), Color.ToString(CultureInfo.InvariantCulture), Points, Text);

    /// <returns>Null for anything that is not a proper mark: it may come from another player's PC.</returns>
    public static Mark Read(string text)
    {
        var parts = (text ?? "").Split(Between, Fields);
        if (parts.Length != Fields || !TryNumber(parts[0], out var kind) || !TryNumber(parts[1], out var x) || !TryNumber(parts[2], out var z)
            || !TryNumber(parts[3], out var shape) || !TryNumber(parts[4], out var color) || parts[5].Length > MostPoints * 12)
            return null;
        var mark = new Mark((MarkKind)kind, x, z, shape, color, Clean(parts[6]), parts[5]);
        return mark.Proper() ? mark : null;
    }

    private bool Proper()
    {
        if (X is < -Edge or > Edge || Z is < -Edge or > Edge || Color is < 0 or >= Colors)
            return false;
        switch (Kind)
        {
            case MarkKind.Symbol:
                return Points == "" && Shape is >= 0 and < Symbols.ForPlayers;
            case MarkKind.Text:
                return Points == "" && Text != "";
            case MarkKind.Line:
                var points = Points.Split(' ');
                return points.Length is >= 1 and < MostPoints && points.All(p => p.Split(',') is { Length: 2 } two
                    && TryNumber(two[0], out var x) && TryNumber(two[1], out var z)
                    && Math.Abs((long)X + x) <= Edge && Math.Abs((long)Z + z) <= Edge);
            default:
                return false;
        }
    }

    /// <summary>One line without control characters, not too long.</summary>
    public static string Clean(string text)
    {
        var clean = new StringBuilder();
        foreach (var rune in (text ?? "").EnumerateRunes())
        {
            if (Rune.IsControl(rune) || rune == Rune.ReplacementChar || Rune.GetUnicodeCategory(rune) is UnicodeCategory.Format or UnicodeCategory.LineSeparator or UnicodeCategory.ParagraphSeparator)
                continue;
            if (clean.Length + rune.Utf16SequenceLength > LongestText)
                break;
            clean.Append(rune.ToString());
        }

        return clean.ToString().Trim();
    }

    private static int Number(string text) => int.Parse(text, CultureInfo.InvariantCulture);

    private static bool TryNumber(string text, out int number) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
}

/// <summary>All marks of a world. The host keeps it; players ask for changes, and nothing that is asked is trusted.</summary>
public sealed class MarkBook
{
    public const int MostMarks = 200;
    public const int MostLines = 60;

    private readonly SortedDictionary<int, Mark> _marks = new();
    private int _next = 1;

    /// <summary>Null as the mark: it is gone.</summary>
    public event Action<int, Mark> Changed;

    public IReadOnlyDictionary<int, Mark> Marks => _marks;

    public static string AskAdd(Mark mark) => $"add|{mark}";
    public static string AskSet(int id, Mark mark) => $"set|{id.ToString(CultureInfo.InvariantCulture)}|{mark}";
    public static string AskRemove(int id) => $"del|{id.ToString(CultureInfo.InvariantCulture)}";

    /// <summary>Why there is no room for this mark, null if there is.</summary>
    public static string Full(IEnumerable<Mark> marks, Mark mark)
    {
        var (all, lines) = (0, 0);
        foreach (var known in marks)
        {
            all++;
            lines += known.Kind == MarkKind.Line ? 1 : 0;
        }

        if (all >= MostMarks)
            return $"The map is full: {MostMarks} markings. Erase some first.";
        return mark.Kind == MarkKind.Line && lines >= MostLines ? $"The map is full: {MostLines} lines. Erase some first." : null;
    }

    /// <returns>Null when it was done, otherwise why not.</returns>
    public string Do(string request)
    {
        var parts = (request ?? "").Split('|', 2);
        var rest = parts.ElementAtOrDefault(1) ?? "";
        switch (parts[0])
        {
            case "add":
                var added = Mark.Read(rest);
                if (added == null)
                    return "not a proper mark";
                if (Full(_marks.Values, added) is { } full)
                    return full;
                Put(_next++, added);
                return null;
            case "set":
                var both = rest.Split('|', 2);
                var changed = Mark.Read(both.ElementAtOrDefault(1));
                if (changed == null || !int.TryParse(both[0], out var id) || !_marks.TryGetValue(id, out var old) || old.Kind != changed.Kind)
                    return "not a proper change, or the mark is gone";
                if (old != changed)
                    Put(id, changed);
                return null;
            case "del":
                if (!int.TryParse(rest, out var gone) || !_marks.Remove(gone))
                    return "no such mark";
                Changed?.Invoke(gone, null);
                return null;
            default:
                return "unknown request";
        }
    }

    public void RemoveAll()
    {
        foreach (var id in _marks.Keys.ToList())
        {
            _marks.Remove(id);
            Changed?.Invoke(id, null);
        }
    }

    private void Put(int id, Mark mark)
    {
        _marks[id] = mark;
        Changed?.Invoke(id, mark);
    }

    public string Save() => string.Join('\n', _marks.Values);

    /// <returns>How many lines could not be read.</returns>
    public int Load(string text)
    {
        RemoveAll();
        var bad = 0;
        foreach (var line in (text ?? "").Split('\n', StringSplitOptions.RemoveEmptyEntries))
        {
            var mark = Mark.Read(line);
            if (mark == null || Full(_marks.Values, mark) != null)
                bad++;
            else
                Put(_next++, mark);
        }

        return bad;
    }
}

/// <summary>So many at once, and then so many per second.</summary>
public sealed class RateLimit
{
    private readonly float _most;
    private readonly float _perSecond;
    private float _left;
    private float _last;

    public RateLimit(float most, float perSecond) => (_most, _perSecond, _left) = (most, perSecond, most);

    public bool Allows(float now)
    {
        _left = Math.Min(_most, _left + (now - _last) * _perSecond);
        _last = now;
        if (_left < 1f)
            return false;
        _left--;
        return true;
    }
}

/// <summary>Takes back what this player did to the map, the last thing first.</summary>
public sealed class MarkUndo
{
    private const int Most = 30;
    private readonly List<(int Id, Mark Before, Mark After)> _done = new();

    /// <summary>A new mark whose number only the host knows yet.</summary>
    private readonly List<Mark> _asked = new();

    public int Count => _done.Count;

    public void Added(Mark mark)
    {
        _asked.Add(mark);
        if (_asked.Count > Most)
            _asked.RemoveAt(0);
    }

    /// <param name="after">Null: erased.</param>
    public void Did(int id, Mark before, Mark after)
    {
        _done.Add((id, before, after));
        if (_done.Count > Most)
            _done.RemoveAt(0);
    }

    /// <summary>A mark is new on the map: is it the one this player asked for?</summary>
    public void Seen(int id, Mark mark)
    {
        if (_asked.Remove(mark))
            Did(id, null, mark);
    }

    /// <returns>What to ask the host for, null when there is nothing left to take back.</returns>
    public string Back(IReadOnlyDictionary<int, Mark> marks)
    {
        while (_done.Count > 0)
        {
            var (id, before, after) = _done[^1];
            _done.RemoveAt(_done.Count - 1);
            var now = marks.GetValueOrDefault(id);
            // Somebody else may have changed it since: then it is not ours to take back.
            if (now != after)
                continue;
            if (before == null)
                return MarkBook.AskRemove(id);
            if (after != null)
                return MarkBook.AskSet(id, before);
            return MarkBook.AskAdd(before);
        }

        return null;
    }

    public void Clear()
    {
        _done.Clear();
        _asked.Clear();
    }
}
