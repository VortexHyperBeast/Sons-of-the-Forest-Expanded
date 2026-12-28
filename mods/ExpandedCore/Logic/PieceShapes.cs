using System.Globalization;
using System.Numerics;

namespace ExpandedCore;

/// <summary>Where the logs and planks of a piece were before a hit bent it, so that they get exactly there again.</summary>
public sealed class PieceShapes
{
    /// <summary>Metres. A hit moves a log less than this; what is farther away was built anew in the meantime.</summary>
    public const float Farthest = 1.5f;

    private const string Format = "1";
    private const float SamePlace = 0.01f;
    private const float SameTurn = 0.99999f; // Of the dot product: about half a degree.
    private const int Numbers = 7;

    private readonly Dictionary<long, Part[]> _shapes = new();

    public readonly record struct Part(Vector3 Place, Quaternion Turn);

    public int Count => _shapes.Count;

    /// <summary>A piece bends once and then only gets weaker, so the last one told is the right one.</summary>
    public void Remember(long key, IEnumerable<Part> parts) => _shapes[key] = parts.ToArray();

    /// <summary>The piece is whole: where its parts belong, once.</summary>
    /// <returns>Null when nothing is known, or when somebody added, removed or rebuilt parts since.</returns>
    public IReadOnlyList<Part> Take(long key, IReadOnlyList<Part> now)
    {
        if (!_shapes.Remove(key, out var before) || before.Length != now.Count)
            return null;
        for (var i = 0; i < before.Length; i++)
        {
            if (Vector3.Distance(before[i].Place, now[i].Place) > Farthest)
                return null;
        }

        return before;
    }

    public static bool Same(Part a, Part b) => Vector3.Distance(a.Place, b.Place) < SamePlace && Math.Abs(Quaternion.Dot(a.Turn, b.Turn)) > SameTurn;

    /// <param name="stillBent">Destroyed pieces are left out.</param>
    public string Save(Func<long, bool> stillBent) => Format + "|" + string.Join(";", _shapes.Where(s => stillBent(s.Key)).Select(s =>
        $"{s.Key.ToString(CultureInfo.InvariantCulture)}:{string.Join(",", s.Value.SelectMany(p => new[] { p.Place.X, p.Place.Y, p.Place.Z, p.Turn.X, p.Turn.Y, p.Turn.Z, p.Turn.W }).Select(n => n.ToString("0.#####", CultureInfo.InvariantCulture)))}"));

    /// <summary>A piece that cannot be read is left as the game repairs it. What was bent since the start counts more than the text.</summary>
    public void Load(string text)
    {
        var halves = (text ?? "").Split('|');
        if (halves.Length != 2 || halves[0] != Format)
            return;
        foreach (var piece in halves[1].Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var words = piece.Split(':');
            if (words.Length != 2 || !long.TryParse(words[0], NumberStyles.Integer, CultureInfo.InvariantCulture, out var key) || _shapes.ContainsKey(key))
                continue;
            var numbers = new List<float>();
            foreach (var word in words[1].Split(','))
            {
                if (float.TryParse(word, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) && float.IsFinite(number))
                    numbers.Add(number);
                else
                    break;
            }

            if (numbers.Count != words[1].Split(',').Length || numbers.Count % Numbers != 0)
                continue;
            _shapes[key] = numbers.Chunk(Numbers).Select(n => new Part(new Vector3(n[0], n[1], n[2]), new Quaternion(n[3], n[4], n[5], n[6]))).ToArray();
        }
    }
}
