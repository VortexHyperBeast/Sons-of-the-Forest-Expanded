namespace ExpandedCore;

/// <summary>
/// How much harder a strong rider is thrown off the Knight V. The numbers multiply the game's own limits, so level 0 rides as in the game,
/// and a hit that is hard enough still throws everybody.
/// </summary>
public static class KnightVRules
{
    public const int FullAtLevel = 30; // Or the game's highest level, if that is lower.
    public const int LeastPercent = 0;
    public const int UsualPercent = 100;
    public const int MostPercent = 200;

    /// <summary>More of the sudden change of speed it takes: hits, hard landings.</summary>
    private const float HitBonus = 0.6f;

    /// <summary>A higher speed below which nothing throws anybody.</summary>
    private const float SpeedBonus = 0.5f;

    /// <summary>Longer and higher in the air before the rider loses the wheel. Fall damage itself stays the game's.</summary>
    private const float AirBonus = 0.5f;

    public readonly record struct Grip(float Hit, float Speed, float Air)
    {
        public static readonly Grip Game = new(1f, 1f, 1f);
    }

    public static Grip For(int level, int maxLevel, int percent)
    {
        var full = maxLevel > 0 ? Math.Min(maxLevel, FullAtLevel) : FullAtLevel;
        var share = Math.Clamp(level / (float)full, 0f, 1f) * Math.Clamp(percent, LeastPercent, MostPercent) / 100f;
        return new Grip(1f + HitBonus * share, 1f + SpeedBonus * share, 1f + AirBonus * share);
    }
}
