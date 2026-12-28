namespace ExpandedCore;

/// <summary>The horn that calls allies: two long low notes, the second a little higher. Worked out here, nothing is recorded or taken from elsewhere.</summary>
public static class HornSound
{
    public const double Seconds = 3.6;
    private const double Low = 146.8, High = 196.0;

    public static byte[] Make()
    {
        var turn = 0.0;
        var breath = new Random(11);
        return EngineSound.Wave(t =>
        {
            var second = t > 1.35;
            var (begun, lasts) = second ? (t - 1.35, 2.2) : (t, 1.25);
            // It starts too low and is pushed up, as with real lips, and shakes a little at the end.
            var tone = (second ? High : Low) * (1 - 0.09 * Math.Exp(-begun * 14)) * (1 + 0.006 * Math.Sin(2 * Math.PI * 5.2 * t) * Math.Min(1, begun));
            turn += 2 * Math.PI * tone / EngineSound.Rate;
            var strength = Math.Min(1, begun / 0.09) * Math.Clamp((lasts - begun) / 0.35, 0, 1);
            var sum = 0.0;
            // The louder, the brighter.
            for (var i = 1; i <= 9; i++)
                sum += Math.Sin(turn * i + i * 0.4) * Math.Pow(0.5 + 0.17 * strength, i - 1);
            return Math.Tanh(sum * 0.8) * strength * 0.85 + (breath.NextDouble() * 2 - 1) * 0.025 * strength;
        }, Seconds);
    }
}
