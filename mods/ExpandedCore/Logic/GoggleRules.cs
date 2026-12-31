namespace ExpandedCore;

/// <summary>What the thermal view knows about somebody.</summary>
public enum Warmth
{
    Enemy,
    Friend,
    Animal,
}

/// <summary>Numbers of the night vision goggles: the dark edge, how warm somebody looks, the switch on the gamepad.</summary>
public static class GoggleRules
{
    public const int EdgeWidth = 256;
    public const int EdgeHeight = 144;
    public const int MostEdge = 150;
    public const int UsualEdge = 100;
    public const int MostBrightness = 10;
    public const int UsualBrightness = 4;
    public const int LeastHeat = 20;
    public const int UsualHeat = 60;
    public const float Range = 100f;
    private const float FadeFrom = 70f;
    private const float CoolsIn = 60f;

    // The opening is an oval: it touches the sides of the screen and is higher than the screen, so only the corners are wide.
    private const float HalfWidth = 0.51f;
    private const float HalfHeight = 0.625f;
    private const float Softness = 0.16f;

    /// <param name="x">0 to 1 across the screen.</param>
    /// <param name="y">0 to 1 up the screen.</param>
    /// <param name="percent">0 is no edge, 100 the usual one, more leaves a smaller opening.</param>
    /// <returns>0 is clear, 1 is black.</returns>
    public static float Edge(float x, float y, int percent)
    {
        if (percent <= 0)
            return 0f;
        var open = 1.5f - 0.5f * Math.Min(percent, MostEdge) / 100f;
        var across = (x - 0.5f) / (HalfWidth * open);
        var up = (y - 0.5f) / (HalfHeight * open);
        var outside = (MathF.Sqrt(across * across + up * up) - (1f - Softness)) / Softness;
        var t = Math.Clamp(outside, 0f, 1f);
        return t * t * (3f - 2f * t);
    }

    /// <summary>How black each point of the picture of the edge is, row by row from the bottom.</summary>
    public static byte[] EdgePicture(int percent)
    {
        var picture = new byte[EdgeWidth * EdgeHeight];
        // All four quarters are the same.
        for (var y = 0; y < EdgeHeight / 2; y++)
        for (var x = 0; x < EdgeWidth / 2; x++)
        {
            var black = (byte)MathF.Round(255f * Edge((x + 0.5f) / EdgeWidth, (y + 0.5f) / EdgeHeight, percent));
            var (row, other) = (y * EdgeWidth, (EdgeHeight - 1 - y) * EdgeWidth);
            picture[row + x] = black;
            picture[row + EdgeWidth - 1 - x] = black;
            picture[other + x] = black;
            picture[other + EdgeWidth - 1 - x] = black;
        }

        return picture;
    }

    // How much the goggles multiply the light in a dark forest at the usual brightness, as a power of 2: the look of test-run352, which was good.
    // Made of the game's limit of -3.15, our 2 steps and its green filter of 0.104, which is 0.0105 in linear light.
    private const float NightGain = -1.42f;
    private const float PerStep = 0.5f;

    /// <summary>
    /// What is done to the picture. The game's own goggles set limits for the camera's automatic exposure that are the wrong way round (15 to -3.15),
    /// so it always stays at the brightest: snow under the moon is one green area (test-run420). And their color filter lets through nothing but green.
    /// Ours brightens as much where it is dark, and less where there is light.
    /// </summary>
    public static Grade GradeOf(bool thermal, int brightness)
    {
        var steps = Math.Clamp(brightness, 0, MostBrightness) - UsualBrightness;
        // Thermal: dimmer and nearly grey, so that the warm ones stand out.
        var after = (thermal ? 0.6f : 1.5f) + steps * 0.1f;
        var gain = NightGain + steps * PerStep;
        return thermal ? new Grade(after - gain, after, 0.45f, 0.6f, 0.55f, -45f) : new Grade(after - gain, after, 0f, 1f, 0f, null);
    }

    /// <summary>How strongly somebody is painted, 0 to 1. Far away it fades out, and a dead body cools down.</summary>
    /// <param name="deadFor">Seconds, negative while alive.</param>
    public static float Heat(Warmth who, float distance, float deadFor, int percent)
    {
        var strength = Math.Clamp(percent, LeastHeat, 100) / 100f * (who == Warmth.Enemy ? 1f : 0.7f);
        var near = Math.Clamp((Range - distance) / (Range - FadeFrom), 0f, 1f);
        var alive = deadFor < 0f ? 1f : Math.Clamp(1f - deadFor / CoolsIn, 0f, 1f);
        return strength * near * alive;
    }

    /// <summary>Generous: a wide view, and somebody who moved since he was last looked at.</summary>
    /// <param name="ahead">Metres in the direction of the view.</param>
    public static bool MayBeInView(float ahead, float distance) => distance < 8f || ahead > distance * 0.2f;

    /// <summary>How somebody shall look on the screen: enemies orange, friends blue so that nobody shoots them, animals a dim yellow.</summary>
    public static (float Red, float Green, float Blue) Look(Warmth who) => who switch
    {
        Warmth.Enemy => (1f, 0.32f, 0.04f),
        Warmth.Friend => (0.08f, 0.45f, 0.9f),
        _ => (0.45f, 0.38f, 0.08f),
    };

    /// <summary>The color to paint with, so that <see cref="Look"/> is left after everything that is done to the picture. Linear light.</summary>
    public static (float Red, float Green, float Blue) Color(Warmth who, Grade grade)
    {
        var (red, green, blue) = Look(who);
        var grey = Grey(red, green, blue);
        var keep = 1f + (grade.Saturation ?? 0f) / 100f;
        var light = MathF.Pow(2f, grade.After);
        float Back(float wanted, float filter) => filter <= 0f ? 0f : Math.Max(0f, grey + (wanted - grey) / keep) / (filter * light);
        return (Back(red, grade.Red), Back(green, grade.Green), Back(blue, grade.Blue));
    }

    /// <summary>What becomes of a color on its way to the screen, for the tests.</summary>
    public static (float Red, float Green, float Blue) Shown(float red, float green, float blue, Grade grade)
    {
        var light = MathF.Pow(2f, grade.After);
        (red, green, blue) = (red * light * grade.Red, green * light * grade.Green, blue * light * grade.Blue);
        var grey = Grey(red, green, blue);
        var keep = 1f + (grade.Saturation ?? 0f) / 100f;
        return (grey + (red - grey) * keep, grey + (green - grey) * keep, grey + (blue - grey) * keep);
    }

    private static float Grey(float red, float green, float blue) => 0.2126f * red + 0.7152f * green + 0.0722f * blue;
}

/// <param name="Darkest">The lowest light the camera adapts to: the lower, the brighter the dark becomes.</param>
/// <param name="After">Brighter afterwards, as a power of 2.</param>
/// <param name="Red">The color filter, in linear light.</param>
/// <param name="Saturation">-100 to 100, or as in the game's goggles.</param>
public readonly record struct Grade(float Darkest, float After, float Red, float Green, float Blue, float? Saturation);

/// <summary>Two buttons at the same time, once per press.</summary>
public sealed class BothPressed
{
    private bool _done;

    public bool Look(bool first, bool second)
    {
        if (!first && !second)
            _done = false;
        if (!first || !second || _done)
            return false;
        _done = true;
        return true;
    }
}
