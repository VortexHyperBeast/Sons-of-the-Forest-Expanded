namespace ExpandedCore;

/// <summary>The numbers of the better flashlight. All of them build on the game's own light, so its battery dimming stays.</summary>
public static class FlashlightRules
{
    public const float UsualBrightness = 2.2f;
    public const float LeastBrightness = 1f;
    public const float MostBrightness = 4f;
    public const float UsualWidth = 1.45f;
    public const float UsualReach = 1.6f;
    public const float LeastSize = 1f;
    public const float MostSize = 2f;

    private const float WidestCone = 115f; // Degrees. Wider looks like a lamp and lights far more of the world each frame.
    private const float SoftInnerPercent = 30f; // Smaller = the middle fades out to the edge more gently.
    private const float Near = 1.5f; // Metres. Closer than this the light is only as strong as in the game.
    private const float Far = 7f;

    public static float Angle(float game, float width) => Math.Max(game, Math.Min(WidestCone, game * Clamp(width, LeastSize, MostSize)));

    public static float InnerPercent(float game) => Math.Min(game, SoftInnerPercent);

    public static float Range(float game, float reach) => game * Clamp(reach, LeastSize, MostSize);

    /// <summary>A light counted in lumen spreads them over its cone: this keeps a wider one as bright in every direction.</summary>
    public static float ConeFix(float oldAngle, float newAngle) => Spread(newAngle) / Spread(oldAngle);

    /// <summary>Extra strength for what is <paramref name="distance"/> metres ahead: none up close, all of it from 7 m.</summary>
    public static float Boost(float brightness, float distance)
    {
        var far = Clamp((distance - Near) / (Far - Near), 0f, 1f);
        return 1f + (Clamp(brightness, LeastBrightness, MostBrightness) - 1f) * far;
    }

    private static float Spread(float angle) => (float)(1.0 - Math.Cos(angle * Math.PI / 360.0));

    private static float Clamp(float value, float least, float most) => Math.Max(least, Math.Min(most, value));
}
