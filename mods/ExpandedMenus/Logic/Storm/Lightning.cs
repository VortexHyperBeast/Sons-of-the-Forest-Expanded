namespace ExpandedMenus.Storm;

/// <summary>
/// When and where lightning strikes. Always the same for the same moment. Each strike flickers at most twice and is seconds away
/// from the next: far from the three flashes in a second that can be a danger for some people.
/// </summary>
public static class Lightning
{
    /// <summary>In every stretch of this many seconds there is one strike.</summary>
    public const float Every = 9;

    public const float Lasts = 1.1f;

    /// <param name="Light">0 to 1, how bright the sky is.</param>
    /// <param name="Bolt">0 to 1, how bright the bolt itself is.</param>
    /// <param name="Side">Where it is, -1 (left end of the picture) to 1.</param>
    /// <param name="Seed">Its shape.</param>
    public readonly record struct Strike(float Light, float Bolt, float Side, int Seed);

    public static double Begins(int number) => number * Every + 1.5 + Noise.Of(number, 5) * (Every - Lasts - 3);

    public static Strike At(double seconds)
    {
        var number = (int)Math.Floor(seconds / Every);
        var age = (float)(seconds - Begins(number));
        if (age is < 0 or > Lasts)
            return default;
        var second = 0.16f + 0.14f * Noise.Of(number, 6);
        var light = 0.75f * Pulse(age, 0.05f, 0.16f) + Pulse(age - second, 0.05f, 0.42f);
        var bolt = Math.Max(Pulse(age, 0.03f, 0.1f), Pulse(age - second, 0.03f, 0.2f));
        // Some strikes are behind the clouds: only their light is seen.
        var hidden = Noise.Of(number, 8) < 0.35f;
        return new Strike(Math.Min(1, light) * (0.6f + 0.4f * Noise.Of(number, 9)), hidden ? 0 : bolt, Noise.Of(number, 7) * 1.7f - 0.7f, number);
    }

    private static float Pulse(float age, float rise, float fall) =>
        age <= 0 ? 0 : age < rise ? age / rise : MathF.Exp(-(age - rise) / fall) * Math.Clamp((Lasts - age) / 0.3f, 0, 1);
}
