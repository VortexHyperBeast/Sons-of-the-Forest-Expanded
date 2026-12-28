using System.Globalization;

namespace ExpandedCore;

public enum MateState
{
    Up,
    Busy,
    Cave,
    Down,
}

/// <summary>What every player tells the others about themselves. Written as one short line, for the network.</summary>
/// <param name="Net">The network number of the body, to find it on every PC.</param>
/// <param name="Health">Percent, like food and water.</param>
/// <param name="Left">Seconds until a player on the ground wakes up somewhere else, 0 when that is not known.</param>
public sealed record Mate(string Name, string Net, int Health, int Food, int Water, MateState State, int Left, int X, int Y, int Z)
{
    private const char Between = ';';
    private const int Fields = 10, LongestNet = 16, Low = 20;

    public bool Hungry => Food < Low;
    public bool Thirsty => Water < Low;

    public override string ToString() => string.Join(Between, Text(Health), Text(Food), Text(Water), Text((int)State), Text(Left), Text(X), Text(Y), Text(Z), Net, SaveRound.CleanName(Name));

    /// <returns>Null for anything that is not proper: it comes from another player's PC.</returns>
    public static Mate Read(string text)
    {
        // The name is last: it may hold everything.
        var parts = (text ?? "").Split(Between, Fields);
        if (parts.Length != Fields)
            return null;
        var numbers = new int[Fields - 2];
        for (var i = 0; i < numbers.Length; i++)
        {
            if (!int.TryParse(parts[i], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out numbers[i]))
                return null;
        }

        var net = parts[Fields - 2];
        if (net.Length > LongestNet || !net.All(c => char.IsAscii(c) && char.IsLetterOrDigit(c)) || !Enum.IsDefined((MateState)numbers[3]))
            return null;
        return new Mate(SaveRound.CleanName(parts[Fields - 1]), net, Percent(numbers[0]), Percent(numbers[1]), Percent(numbers[2]), (MateState)numbers[3],
            Math.Clamp(numbers[4], 0, 3600), Math.Clamp(numbers[5], -Mark.Edge, Mark.Edge), Math.Clamp(numbers[6], -1000, 2000), Math.Clamp(numbers[7], -Mark.Edge, Mark.Edge));
    }

    /// <summary>Is it time to tell the others? What matters goes at once, a walk only now and then.</summary>
    public static bool IsNews(Mate told, Mate now, float since)
    {
        if (told == null)
            return true;
        if (since < 1f || told == now)
            return false;
        if (told.State != now.State || told.Net != now.Net || told.Name != now.Name || Math.Abs(told.Health - now.Health) >= 5 || told.Hungry != now.Hungry || told.Thirsty != now.Thirsty)
            return true;
        // The time left runs by itself on every PC.
        return since >= 5f && (Math.Abs(told.X - now.X) + Math.Abs(told.Z - now.Z) >= 10 || told.Health != now.Health || Math.Abs(told.Food - now.Food) >= 5 || Math.Abs(told.Water - now.Water) >= 5);
    }

    /// <param name="since">Seconds since this was told.</param>
    public string Status(float since) => State switch
    {
        MateState.Down => Left > 0 ? $"down, {Math.Max(0, Left - (int)since)} s" : "down",
        _ when Hungry && Thirsty => "hungry, thirsty",
        _ when Hungry => "hungry",
        _ when Thirsty => "thirsty",
        MateState.Cave => "in a cave",
        MateState.Busy => "busy",
        _ => "",
    };

    private static int Percent(int number) => Math.Clamp(number, 0, 100);
    private static string Text(int number) => number.ToString(CultureInfo.InvariantCulture);
}

/// <summary>Words for where something is, seen from a player.</summary>
public static class Bearing
{
    private static readonly string[] Names = { "north", "north-east", "east", "south-east", "south", "south-west", "west", "north-west" };

    /// <param name="x">To the east, in metres.</param>
    /// <param name="z">To the north, in metres.</param>
    public static string Way(float x, float z) => Names[(int)MathF.Round((MathF.Atan2(x, z) * 180f / MathF.PI + 360f) / 45f) % 8];

    public static string Far(float metres) => metres < 1000f
        ? FormattableString.Invariant($"{(metres < 100f ? MathF.Round(metres) : MathF.Round(metres / 10f) * 10f):0} m")
        : FormattableString.Invariant($"{metres / 1000f:0.0} km");

    public static string Words(float fromX, float fromZ, float toX, float toZ)
    {
        var (x, z) = (toX - fromX, toZ - fromZ);
        var far = MathF.Sqrt(x * x + z * z);
        return far < 8f ? "right here" : $"{Far(far)} {Way(x, z)}";
    }
}
