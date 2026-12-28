using System.Globalization;

namespace ExpandedCore;

public enum PingKind
{
    Look,
    Come,
    Help,
}

/// <summary>A player points at a place on the map, for a short time.</summary>
/// <param name="Number">Goes up with every ping, so that two at the same place are two.</param>
public sealed record Ping(PingKind Kind, int X, int Z, int Number, string Name)
{
    public override string ToString() => $"{Text((int)Kind)};{Text(X)};{Text(Z)};{Text(Number)};{SaveRound.CleanName(Name)}";

    /// <returns>Null for anything that is not proper: it comes from another player's PC.</returns>
    public static Ping Read(string text)
    {
        var parts = (text ?? "").Split(';', 5);
        if (parts.Length != 5 || !Try(parts[0], out var kind) || !Enum.IsDefined((PingKind)kind) || !Try(parts[1], out var x) || !Try(parts[2], out var z) || !Try(parts[3], out var number)
            || x is < -Mark.Edge or > Mark.Edge || z is < -Mark.Edge or > Mark.Edge)
            return null;
        return new Ping((PingKind)kind, x, z, number, SaveRound.CleanName(parts[4]));
    }

    /// <summary>What the map shows. Colours are those of the map: 1 red, 3 yellow, 5 cyan.</summary>
    public Mark OnMap() => Kind switch
    {
        PingKind.Come => Mark.Symbol(X, Z, Symbols.Find("flag"), 5, Name),
        PingKind.Help => Mark.Symbol(X, Z, Symbols.Find("help"), 1, Name),
        _ => Mark.Symbol(X, Z, Symbols.Find("pin"), 3, Name),
    };

    /// <param name="where">From <see cref="Bearing.Words"/>.</param>
    public string Words(string where) => Kind switch
    {
        PingKind.Come => $"{Name}: come here! {where}",
        PingKind.Help => $"{Name} needs help! {where}",
        _ => $"{Name}: look there, {where}",
    };

    private static bool Try(string text, out int number) => int.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out number);
    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}

/// <summary>On the host: one ping per player, for some time, and not too often.</summary>
public sealed class PingBook
{
    public const float Lasts = 60f, AtLeast = 1.5f;

    private readonly Dictionary<string, float> _until = new();
    private int _number;

    public int Count => _until.Count;

    /// <returns>What everybody is told, null when it is refused.</returns>
    public Ping Add(string who, Ping asked, float now)
    {
        if (asked == null || (_until.TryGetValue(who, out var until) && until - Lasts + AtLeast > now))
            return null;
        _until[who] = now + Lasts;
        return asked with { Number = ++_number };
    }

    /// <summary>Whose ping is over.</summary>
    public List<string> Over(float now)
    {
        var over = _until.Where(p => p.Value <= now).Select(p => p.Key).ToList();
        foreach (var who in over)
            _until.Remove(who);
        return over;
    }

    public void Clear() => _until.Clear();
}
