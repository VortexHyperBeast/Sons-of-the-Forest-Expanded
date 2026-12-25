using System.Globalization;

namespace ExpandedCore;

/// <summary>Places where characters got stuck. Kept in the world, so that nobody is put there and a rescue there is quick.</summary>
public sealed class BadSpots
{
    public const int Most = 40;
    private const float SameSpot = 4f;
    private const int KnownAfter = 2;

    private sealed class Spot
    {
        public float X;
        public float Y;
        public float Z;
        public int Count;
    }

    private readonly List<Spot> _spots = new();

    public int Count => _spots.Count;

    /// <returns>How often somebody got stuck here, with this time.</returns>
    public int Add(float x, float y, float z)
    {
        var spot = Find(x, y, z);
        if (spot != null)
            return ++spot.Count;
        if (_spots.Count >= Most)
            _spots.Remove(_spots.MinBy(s => s.Count)); // Of equal ones the oldest.
        _spots.Add(new Spot { X = x, Y = y, Z = z, Count = 1 });
        return 1;
    }

    /// <summary>It happened here more than once.</summary>
    public bool Known(float x, float y, float z) => Find(x, y, z)?.Count >= KnownAfter;

    /// <summary>Somebody got stuck here at least once.</summary>
    public bool Near(float x, float y, float z) => Find(x, y, z) != null;

    public override string ToString() =>
        string.Join(';', _spots.Select(s => FormattableString.Invariant($"{s.X:0.#} {s.Y:0.#} {s.Z:0.#} {s.Count}")));

    /// <summary>Leaves out what cannot be read.</summary>
    public static BadSpots Parse(string text)
    {
        var spots = new BadSpots();
        foreach (var part in (text ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries).Take(Most))
        {
            var words = part.Split(' ');
            if (words.Length == 4 && Number(words[0], out var x) && Number(words[1], out var y) && Number(words[2], out var z) &&
                int.TryParse(words[3], out var count) && count > 0)
                spots._spots.Add(new Spot { X = x, Y = y, Z = z, Count = count });
        }

        return spots;
    }

    private static bool Number(string text, out float number) =>
        float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);

    private Spot Find(float x, float y, float z) =>
        _spots.Where(s => Away(s, x, y, z) <= SameSpot).MinBy(s => Away(s, x, y, z));

    private static float Away(Spot s, float x, float y, float z) =>
        MathF.Sqrt(MathF.Pow(s.X - x, 2) + MathF.Pow(s.Y - y, 2) + MathF.Pow(s.Z - z, 2));
}
