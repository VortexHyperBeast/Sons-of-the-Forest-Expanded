namespace ExpandedCore;

/// <summary>The host's notes that tell a guest's script when to go on, such as "guns3".</summary>
public static class TestNotes
{
    /// <summary>The test console stops waiting when an answer starts with this.</summary>
    public const string TooLate = "FAIL too late";

    public static string Expect(string wanted, string now)
    {
        if (now == wanted)
            return $"PASS the note is \"{now}\"";
        var (name, number) = Split(wanted);
        var (nameNow, numberNow) = Split(now);
        return number > 0 && name == nameNow && numberNow > number
            ? $"{TooLate}, the host is already at \"{now}\""
            : $"FAIL the note is \"{now}\"";
    }

    private static (string Name, int Number) Split(string note)
    {
        var name = (note ?? "").TrimEnd('0', '1', '2', '3', '4', '5', '6', '7', '8', '9');
        return (name, int.TryParse((note ?? "")[name.Length..], out var number) ? number : 0);
    }
}
