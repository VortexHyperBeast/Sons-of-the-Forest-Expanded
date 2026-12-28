namespace ExpandedCore;

/// <summary>Makes the sound of the small engine and the rotor, as a WAV file of one second that repeats without a click.</summary>
public static class EngineSound
{
    public const int Rate = 22050;

    /// <summary>Two strokes a turn at a calm speed. Faster or slower is done by the pitch when it is played.</summary>
    public static byte[] Engine() => Wave(t =>
    {
        // Whole numbers of waves in the second, otherwise the end does not fit the start.
        var sum = 0.0;
        for (var i = 1; i <= 12; i++)
            sum += Math.Sin(2 * Math.PI * 44 * i * t + i * i * 0.7) / Math.Pow(i, 0.85);
        // Not every stroke is as strong as the one before.
        var stumble = 0.8 + 0.12 * Math.Sin(2 * Math.PI * 11 * t) + 0.08 * Math.Sin(2 * Math.PI * 5 * t + 1);
        var rattle = 0.25 * Math.Sin(2 * Math.PI * 704 * t) * Math.Pow(Math.Max(0, Math.Sin(2 * Math.PI * 22 * t)), 6);
        return Math.Tanh(sum * 0.75 * stumble + rattle);
    });

    /// <summary>The blades: a soft wide "whoosh" six times a second.</summary>
    public static byte[] Rotor()
    {
        var noise = LoopedNoise(new Random(7));
        return Wave(t =>
        {
            var beat = Math.Pow(0.5 + 0.5 * Math.Sin(2 * Math.PI * 6 * t), 3);
            return noise[(int)(t * Rate) % Rate] * (0.15 + 0.85 * beat);
        });
    }

    private static double[] LoopedNoise(Random random)
    {
        var raw = Enumerable.Range(0, Rate).Select(_ => random.NextDouble() * 2 - 1).ToArray();
        var soft = new double[Rate];
        var value = 0.0;
        // The second round starts where the first ended, so the loop has no seam.
        for (var i = 0; i < 2 * Rate; i++)
            soft[i % Rate] = value += (raw[i % Rate] - value) * 0.09;
        var loudest = soft.Max(Math.Abs);
        return soft.Select(s => s / loudest).ToArray();
    }

    internal static byte[] Wave(Func<double, double> at, double seconds = 1)
    {
        var count = (int)(Rate * seconds);
        var bytes = new byte[44 + count * 2];
        using var to = new BinaryWriter(new MemoryStream(bytes));
        to.Write("RIFF"u8);
        to.Write(bytes.Length - 8);
        to.Write("WAVEfmt "u8);
        to.Write(16);
        to.Write((short)1);
        to.Write((short)1);
        to.Write(Rate);
        to.Write(Rate * 2);
        to.Write((short)2);
        to.Write((short)16);
        to.Write("data"u8);
        to.Write(count * 2);
        for (var i = 0; i < count; i++)
            to.Write((short)(Math.Clamp(at((double)i / Rate), -1, 1) * 30000));
        return bytes;
    }
}
