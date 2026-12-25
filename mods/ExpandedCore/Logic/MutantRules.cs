using System.Globalization;

namespace ExpandedCore;

/// <summary>When one of the old mutants (Armsy, Creepy Virginia) may appear. Times are hours since the world began.</summary>
public static class MutantRules
{
    public const int FirstDay = 21; // "After day 20 and not before."
    public const int Armour = 3;
    public const float StaysHours = 40f; // Whoever nobody met is gone after this.
    private const float LeastHours = 96f;
    private const float MostHours = 144f; // On average one in 5 days.
    private const float FirstWithin = 48f;
    private const float WaitsForNight = 14f;

    /// <param name="chance">0 to 1.</param>
    public static float First(int days, float hours, float chance) => Math.Max(hours + (FirstDay - days) * 24f, hours) + FirstWithin * chance;

    /// <param name="chance">0 to 1.</param>
    public static float Next(float hours, float chance) => hours + LeastHours + (MostHours - LeastHours) * chance;

    /// <summary>They come in the dark. Whoever always sleeps through the night meets one by day.</summary>
    public static bool Comes(int days, float hours, float hourOfDay, float due) =>
        days >= FirstDay && hours >= due && (hourOfDay >= 19f || hourOfDay < 5f || hours >= due + WaitsForNight);
}

/// <summary>What is kept in the world: when the next one comes, and who is here now.</summary>
public sealed class MutantDiary
{
    public float Due = -1f;
    public int Id;
    public float Leaves;
    public int Came;

    public string Save() => string.Create(CultureInfo.InvariantCulture, $"1|{Due:0.##}|{Id}|{Leaves:0.##}|{Came}");

    /// <summary>Nothing or nonsense: a new one.</summary>
    public static MutantDiary Load(string text)
    {
        var parts = (text ?? "").Split('|');
        var diary = new MutantDiary();
        return parts.Length == 5 && parts[0] == "1" && Number(parts[1], out diary.Due) && int.TryParse(parts[2], out diary.Id) && Number(parts[3], out diary.Leaves) && int.TryParse(parts[4], out diary.Came)
            ? diary
            : new MutantDiary();
    }

    private static bool Number(string text, out float number) => float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out number) && float.IsFinite(number);
}
